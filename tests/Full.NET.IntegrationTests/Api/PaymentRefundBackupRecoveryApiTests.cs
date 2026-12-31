using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Xml.Linq;
using Amazon.S3.Model;
using Dapper;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.NativeAot;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Files.Contracts;
using Full.NET.Modules.Payments.Connectivity;
using Full.NET.Modules.Payments.Contracts;
using Full.NET.Modules.Payments.Features.SubscriptionBilling;
using Full.NET.Modules.Payments.Persistence;
using Full.NET.Modules.Payments.Security;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Api;

/// <summary>验证真实数据库备份恢复后，已受理退款按原渠道编号落账并产生唯一资金事实。</summary>
[TestClass]
[DoNotParallelize]
public sealed class PaymentRefundBackupRecoveryApiTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public Task Restoring_preserves_original_refund_and_reconciles_without_resubmitting(DatabaseProvider provider) =>
        VerifyRecoveryAsync(provider);

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public Task Relational_restore_recovers_object_key_and_refund_receipt(DatabaseProvider provider) =>
        VerifyRecoveryAsync(provider);

    private static async Task VerifyRecoveryAsync(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = deadline.Token;
        await using var fixture = provider switch
        {
            DatabaseProvider.PostgreSql => await AdditionalDatabaseFixture.StartPostgreSqlAsync(token),
            DatabaseProvider.Oracle => await AdditionalDatabaseFixture.StartAsync(provider, token),
            _ => null
        };
        var sourceConnection = provider switch
        {
            DatabaseProvider.SqlServer => await SharedDatabaseFixture.CreateSqlServerDatabaseAsync(),
            DatabaseProvider.MySql => await SharedDatabaseFixture.CreateMySqlDatabaseAsync(),
            _ => fixture!.ConnectionString
        };
        using var media = new ApplicationRecoveryMedia();
        await using var sourceStore = fixture is not null ? await MinioTestEnvironment.StartAsync() : null;
        await using var recoveryStore = fixture is not null ? await MinioTestEnvironment.StartAsync() : null;
        using var objectCredentials = sourceStore?.UseProcessCredentials();
        var channel = new ControlledRefundChannel();
        using var source = BuildApi(sourceConnection, WithObjectStore(media.SourceSettings, sourceStore));
        await source.InitializeAsync(token, useSchemaTemplate: false);
        using var client = source.CreateClientForHost("localhost");
        await AuthenticateAsync(client);
        var payload = "联合恢复验证"u8.ToArray();
        using var upload = new MultipartFormDataContent();
        var content = new ByteArrayContent(payload);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        upload.Add(content, "file", "recovery.txt");
        using var uploadResponse = await client.PostAsync("/api/v1/files/host-files", upload, token);
        Assert.AreEqual(HttpStatusCode.Created, uploadResponse.StatusCode, await uploadResponse.Content.ReadAsStringAsync(token));
        var file = (await uploadResponse.Content.ReadFromJsonAsync<HostFileResponse>(token))!;
        Assert.AreEqual(Convert.ToHexStringLower(SHA256.HashData(payload)), file.ContentHash);
        var tenant = (await client.GetFromJsonAsync<TenantContextSummary[]>("/api/v1/tenancy/available", token))!
            .Single(item => item.Identifier == "acme").Id;
        var merchant = Guid.CreateVersion7();
        var order = Guid.CreateVersion7();
        var originalOrderNumber = order.ToString("N");
        var creationKey = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var credential = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var protector = source.Services.GetRequiredService<PaymentSecretProtector>();
        await using (var scope = source.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
            var commands = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
            await commands.ExecuteAsync(PaymentMerchantConfigSql.Insert, PaymentSqlParameters.Create(
                ("Id", merchant), ("TenantId", tenant), ("Name", "backup-recovery"),
                ("ChannelKey", PaymentChannelKeys.WeChatNative), ("AppId", "test"), ("MerchantId", "test"),
                ("CertificateSerialNo", "test"), ("NotifyUrl", "https://example.test/notify"), ("ReturnUrl", null),
                ("ApiV3KeyProtected", protector.ProtectApiV3Key(credential)),
                ("PrivateKeyProtected", protector.ProtectPrivateKey("synthetic private key")), ("IsDefault", false),
                ("IsEnabled", true), ("CreatedAtUtc", now), ("UpdatedAtUtc", now), ("Version", 1)), token);
            await commands.ExecuteAsync(PaymentOrderSql.Insert, PaymentSqlParameters.Create(
                ("Id", order), ("TenantId", tenant), ("MerchantConfigId", merchant), ("ChannelKey", PaymentChannelKeys.WeChatNative),
                ("OutTradeNo", originalOrderNumber), ("TradeStateKey", PaymentTradeStateKeys.Succeeded), ("AmountMinor", 100L),
                ("Currency", "CNY"), ("Subject", "backup-recovery"), ("Description", null), ("CodeUrl", null),
                ("ProviderTransactionId", "original-trade"), ("FailMessage", null), ("CreatedAtUtc", now), ("UpdatedAtUtc", now),
                ("PaidAtUtc", now), ("Version", 1), ("IdempotencyKey", creationKey), ("RequestHash", new string('A', 64))), token);
        }

        var orderPath = $"/api/v1/payments/orders/{order:D}";
        using var accepted = await client.PostAsJsonAsync(orderPath + "/refunds", new CreatePaymentRefundRequest(29, "original"), token);
        Assert.AreEqual(HttpStatusCode.Created, accepted.StatusCode, await accepted.Content.ReadAsStringAsync(token));
        var original = await accepted.Content.ReadFromJsonAsync<PaymentRefundResponse>(token);
        Assert.IsNotNull(original);
        Assert.AreEqual(PaymentRefundStateKeys.Processing, original.RefundStateKey);
        Assert.AreEqual(original.OutRefundNo, channel.CreatedRefundNo);
        var refundPath = $"/api/v1/payments/refunds/{original.Id:D}";
        var sourceSerializer = source.Services.GetRequiredService<IIntegrationEventSerializer>();
        Assert.HasCount(0, await ReadFactsAsync(sourceConnection));
        var recoveryPoint = DateTimeOffset.UtcNow;
        var lastTrustedCommit = recoveryPoint;
        var faultAt = recoveryPoint;
        long faultTimestamp = 0;
        HostFileResponse? lateFile = null;
        PaymentRefundSucceededFact? originalFact = null;
        var objectKey = string.Create(CultureInfo.InvariantCulture, $"host/{file.CreatedAtUtc:yyyy}/{file.CreatedAtUtc:MM}/{file.Id:N}");

        async Task AfterBackupAsync()
        {
            // 冻结点后推进模拟渠道和源库；恢复端需读取旧记录并按原编号对账。
            media.Capture();
            if (sourceStore is not null)
            {
                using var storage = sourceStore.CreateAdminClient();
                using var originalObject = await storage.GetObjectAsync(sourceStore.BucketName, objectKey, token);
                await using var archived = File.Create(media.ObjectArchive);
                await originalObject.ResponseStream.CopyToAsync(archived, token);
                using var lateUpload = new MultipartFormDataContent();
                lateUpload.Add(new ByteArrayContent("备份点之后"u8.ToArray()), "file", "after-snapshot.txt");
                using var lateResponse = await client.PostAsync("/api/v1/files/host-files", lateUpload, token);
                Assert.AreEqual(HttpStatusCode.Created, lateResponse.StatusCode);
                lateFile = await lateResponse.Content.ReadFromJsonAsync<HostFileResponse>(token);
                Assert.IsNotNull(lateFile);
            }
            channel.Settled = true;
            await ReconcileAsync(client, HttpStatusCode.OK);
            var settled = await client.GetFromJsonAsync<PaymentRefundResponse>(refundPath, token);
            Assert.AreEqual(PaymentRefundStateKeys.Succeeded, settled!.RefundStateKey);
            var sourceFacts = await ReadFactsAsync(sourceConnection);
            Assert.HasCount(1, sourceFacts);
            originalFact = sourceSerializer.Deserialize<PaymentRefundSucceededFact>(sourceFacts[0]);
            lastTrustedCommit = DateTimeOffset.UtcNow;
            faultAt = DateTimeOffset.UtcNow;
            faultTimestamp = Stopwatch.GetTimestamp();
            if (fixture is not null) source.Dispose();
        }
        var restoredConnection = fixture is null
            ? await DatabaseRecoveryBackup.RestoreAsync(provider, sourceConnection, AfterBackupAsync, token)
            : await DatabaseRecoveryBackup.RestoreAsync(provider, fixture, AfterBackupAsync, token);

        var databaseRestoredAt = DateTimeOffset.UtcNow;
        if (recoveryStore is not null)
        {
            var migrator = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
                {Provider = provider, ConnectionString = restoredConnection}), NullLoggerFactory.Instance);
            Assert.AreEqual(0, (await migrator.MigrateAsync(token)).ExecutedScriptCount);
            using var storage = recoveryStore.CreateAdminClient();
            await using var input = File.OpenRead(media.ObjectArchive);
            Assert.AreEqual(file.ContentHash, Convert.ToHexStringLower(await SHA256.HashDataAsync(input, token)));
            input.Position = 0;
            await storage.PutObjectAsync(new PutObjectRequest
            {
                BucketName = recoveryStore.BucketName, Key = objectKey, InputStream = input,
                ContentType = "text/plain", AutoCloseStream = false
            }, token);
        }
        using var restored = BuildApi(restoredConnection, WithObjectStore(media.Restore(), recoveryStore));
        using var recovered = restored.CreateClientForHost("localhost");
        using var readiness = await recovered.GetAsync("/health/ready", token);
        Assert.AreEqual(HttpStatusCode.OK, readiness.StatusCode, await readiness.Content.ReadAsStringAsync(token));
        await AuthenticateAsync(recovered);
        var filePath = $"/api/v1/files/host-files/{file.Id:D}/content";
        Assert.AreEqual(file, await recovered.GetFromJsonAsync<HostFileResponse>($"/api/v1/files/host-files/{file.Id:D}", token));
        CollectionAssert.AreEqual(payload, await recovered.GetByteArrayAsync(filePath, token));
        if (lateFile is not null)
        {
            using var missing = await recovered.GetAsync($"/api/v1/files/host-files/{lateFile.Id:D}/content", token);
            Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);
        }
        using var denied = restored.CreateClientForHost("localhost");
        denied.DefaultRequestHeaders.Authorization = new("Bearer", await restored.CreateHostAccessTokenAsync([], token));
        using var deniedResponse = await denied.GetAsync(filePath, token);
        Assert.AreEqual(HttpStatusCode.Forbidden, deniedResponse.StatusCode);
        await using (var scope = restored.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
            var merchantConfig = await scope.ServiceProvider.GetRequiredService<IQueryExecutor>()
                .QuerySingleOrDefaultAsync<PaymentMerchantConfigRecord>(PaymentMerchantConfigSql.FindById,
                    PaymentSqlParameters.Create(("MerchantConfigId", merchant)), token);
            Assert.IsNotNull(merchantConfig);
            Assert.AreEqual(tenant, merchantConfig.TenantId);
            Assert.IsTrue(credential == restored.Services.GetRequiredService<PaymentSecretProtector>()
                .UnprotectApiV3Key(merchantConfig.ApiV3KeyProtected!), "恢复密钥环应能解密原商户凭据。");
        }
        var pending = await recovered.GetFromJsonAsync<PaymentRefundResponse>(refundPath, token);
        Assert.AreEqual(original, pending);
        var pendingOrder = await recovered.GetFromJsonAsync<PaymentOrderResponse>(orderPath, token);
        Assert.AreEqual(PaymentTradeStateKeys.Refunding, pendingOrder!.TradeStateKey);
        Assert.HasCount(0, await ReadFactsAsync(restoredConnection));

        await ReconcileAsync(recovered, HttpStatusCode.OK);
        var confirmed = await recovered.GetFromJsonAsync<PaymentRefundResponse>(refundPath, token);
        Assert.IsNotNull(confirmed);
        Assert.AreEqual(original.Id, confirmed.Id);
        Assert.AreEqual(original.OutRefundNo, confirmed.OutRefundNo);
        Assert.AreEqual(original.ProviderRefundId, confirmed.ProviderRefundId);
        Assert.AreEqual(original.Version + 1, confirmed.Version);
        Assert.AreEqual(PaymentRefundStateKeys.Succeeded, confirmed.RefundStateKey);
        await ReconcileAsync(recovered, HttpStatusCode.BadRequest);
        Assert.AreEqual(1, channel.CreateCalls);
        CollectionAssert.AreEqual(new[] { original.OutRefundNo, original.OutRefundNo }, channel.QueriedRefundNumbers);

        var recoveredFact = restored.Services.GetRequiredService<IIntegrationEventSerializer>()
            .Deserialize<PaymentRefundSucceededFact>((await ReadFactsAsync(restoredConnection)).Single());
        Assert.AreEqual(originalFact, sourceSerializer.Deserialize<PaymentRefundSucceededFact>((await ReadFactsAsync(sourceConnection)).Single()));
        Assert.AreEqual(originalFact, recoveredFact);
        Assert.AreEqual(original.Id, recoveredFact.RefundId);
        Assert.AreEqual(order, recoveredFact.Payment.OrderId);
        Assert.AreEqual(tenant, recoveredFact.Payment.TenantId);
        Assert.AreEqual(creationKey, recoveredFact.Payment.CreationKey);
        Assert.AreEqual(29L, recoveredFact.RefundAmountMinor);
        if (recoveryStore is not null)
        {
            var businessRecoveredAt = DateTimeOffset.UtcNow;
            var result = new
            {
                schemaVersion = 1, databaseProvider = provider.ToString(),
                scope = "isolated-refund-object-key-recovery", verifiedRecoveryPointAtUtc = recoveryPoint,
                lastTrustedCommitAtUtc = lastTrustedCommit, faultAtUtc = faultAt, databaseRestoredAtUtc = databaseRestoredAt,
                businessRecoveredAtUtc = businessRecoveredAt,
                observedRpoSeconds = (lastTrustedCommit - recoveryPoint).TotalSeconds,
                observedRtoSeconds = Stopwatch.GetElapsedTime(faultTimestamp).TotalSeconds,
                preBackupObjectSha256 = file.ContentHash, lateObjectExcluded = lateFile is not null,
                protectedCredentialRecovered = true, migrationsReplayed = 0,
                channelRefundSubmissions = channel.CreateCalls, reconciledFacts = 1
            };
            var json = JsonSerializer.Serialize(result);
            Console.WriteLine(json);
            if (Environment.GetEnvironmentVariable("FULLNET_RELATIONAL_RECOVERY_OUTPUT") is {Length: > 0} output)
            {
                using var evidence = new FileStream(Path.Combine(output, $"{provider}.recovery.json"), FileMode.CreateNew);
                await JsonSerializer.SerializeAsync(evidence, result, cancellationToken: token);
            }
        }

        FullNetApiFactory BuildApi(string connection, IReadOnlyDictionary<string, string?> settings) => new(provider, connection, settings,
            configureTestServices: services =>
            services.Replace(ServiceDescriptor.Singleton<IWeChatNativePayClient>(channel)));

        async Task AuthenticateAsync(HttpClient caller) => caller.DefaultRequestHeaders.Authorization = new("Bearer",
            await IntegrationTestAuthHelper.LoginAsHostUserAsync(caller, "admin", cancellationToken: token));

        async Task ReconcileAsync(HttpClient caller, HttpStatusCode expected)
        {
            using var response = await caller.PostAsync(orderPath + "/reconcile", null, token);
            Assert.AreEqual(expected, response.StatusCode, await response.Content.ReadAsStringAsync(token));
        }

        async Task<byte[][]> ReadFactsAsync(string connection)
        {
            await using var observer = Open(connection);
            await observer.OpenAsync(token);
            var messages = await observer.QueryAsync<byte[]>(new CommandDefinition(
                "SELECT Payload FROM fn_outbox_message WHERE MessageType = @Type",
                new { Type = PaymentRefundSucceededFact.EventType }, cancellationToken: token));
            return messages.ToArray();
        }

        DbConnection Open(string connection) => fixture is null ? MyTasksApiTests.Open(provider, connection)
            : RelationalProvider.Create(provider, connection);

        static Dictionary<string, string?> WithObjectStore(Dictionary<string, string?> settings, MinioTestEnvironment? store)
        {
            if (store is not null)
                foreach (var (name, value) in store.CreateInProcessHostSettings()) settings[name] = value;
            return settings;
        }
    }

    private sealed class ApplicationRecoveryMedia : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("fullnet-payment-application-recovery-");
        private readonly string _password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        private readonly string _source;
        private readonly string _archive;

        internal ApplicationRecoveryMedia()
        {
            _source = _root.CreateSubdirectory("source").FullName;
            _archive = Path.Combine(_root.FullName, "application.zip");
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=Full.NET Recovery Test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyEncipherment | X509KeyUsageFlags.DataEncipherment, true));
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
            File.WriteAllBytes(Path.Combine(_source, "active.pfx"), certificate.Export(X509ContentType.Pfx, _password));
        }

        internal Dictionary<string, string?> SourceSettings => Settings(_source);
        internal string ObjectArchive => Path.Combine(_root.FullName, "object.bin");

        internal void Capture()
        {
            var keys = Directory.GetFiles(Path.Combine(_source, "keys"), "key-*.xml");
            Assert.IsGreaterThan(0, keys.Length);
            Assert.IsTrue(keys.All(key => XDocument.Load(key).Descendants().Any(element => element.Name.LocalName == "encryptedSecret")));
            ZipFile.CreateFromDirectory(_source, _archive);
        }

        internal Dictionary<string, string?> Restore()
        {
            var target = Path.Combine(_root.FullName, "restored");
            ZipFile.ExtractToDirectory(_archive, target);
            return Settings(target);
        }

        public void Dispose() => _root.Delete(recursive: true);

        private Dictionary<string, string?> Settings(string directory) => new()
        {
            ["DataProtection:ApplicationName"] = "Full.NET.PaymentApplicationRecovery",
            ["DataProtection:KeyRingPath"] = Path.Combine(directory, "keys"),
            ["DataProtection:CertificatePath"] = Path.Combine(directory, "active.pfx"),
            ["DataProtection:CertificatePassword"] = _password,
            ["Files:Local:RootPath"] = Path.Combine(directory, "files")
        };
    }

    private sealed class ControlledRefundChannel : IWeChatNativePayClient
    {
        internal bool Settled { get; set; }
        internal int CreateCalls { get; private set; }
        internal string? CreatedRefundNo { get; private set; }
        internal List<string> QueriedRefundNumbers { get; } = [];

        public Task<WeChatNativePayResult> CreateNativeOrderAsync(PaymentMerchantConfigRecord merchantConfig, string outTradeNo,
            long amountMinor, string currency, string description, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<WeChatTransactionQueryResult> QueryTransactionByOutTradeNoAsync(PaymentMerchantConfigRecord merchantConfig,
            string outTradeNo, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<WeChatRefundResult> CreateDomesticRefundAsync(PaymentMerchantConfigRecord merchantConfig, string outTradeNo,
            string outRefundNo, long amountMinor, long totalMinor, string currency, string reason, CancellationToken cancellationToken = default)
        {
            CreateCalls++;
            CreatedRefundNo = outRefundNo;
            return Task.FromResult(WeChatRefundResult.Success("original-provider-refund", "PROCESSING"));
        }

        public Task<WeChatRefundQueryResult> QueryDomesticRefundAsync(PaymentMerchantConfigRecord merchantConfig, string outRefundNo,
            CancellationToken cancellationToken = default)
        {
            QueriedRefundNumbers.Add(outRefundNo);
            return Task.FromResult(new WeChatRefundQueryResult(true, "original-provider-refund", outRefundNo,
                Settled ? "SUCCESS" : "PROCESSING", 29L, "CNY", null));
        }
    }
}
