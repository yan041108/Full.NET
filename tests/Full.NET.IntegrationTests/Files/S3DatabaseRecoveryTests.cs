using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Amazon.S3.Model;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.NativeAot;
using Full.NET.Modules.Files.Contracts;
using Full.NET.Modules.Files.Storage;

namespace Full.NET.IntegrationTests.Files;

/// <summary>通过独立数据库快照和对象归档核对 S3 文件的恢复范围与读取边界。</summary>
[TestClass]
[DoNotParallelize]
public sealed class S3DatabaseRecoveryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Restored_metadata_reads_its_original_provider_from_an_independent_bucket(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var ct = deadline.Token;
        await using var database = provider == DatabaseProvider.PostgreSql
            ? await AdditionalDatabaseFixture.StartPostgreSqlAsync(ct)
            : await AdditionalDatabaseFixture.StartAsync(provider, ct);
        await using var originalStore = await MinioTestEnvironment.StartAsync();
        await using var restoredStore = await MinioTestEnvironment.StartAsync();
        Assert.AreNotEqual(originalStore.ServiceUri, restoredStore.ServiceUri);
        Assert.AreNotEqual(originalStore.BucketName, restoredStore.BucketName);
        using var credentials = new MinioProcessCredentials(originalStore);
        using var storageSnapshot = new RecoverySnapshot();

        using var original = new FullNetApiFactory(provider, database.ConnectionString, StorageSettings(originalStore));
        await original.InitializeAsync(ct, useSchemaTemplate: false);
        using var originalClient = original.CreateClientForHost("localhost");
        await AuthenticateAsync(originalClient, ct);
        var payload = "对象备份恢复"u8.ToArray();
        var originalFile = await UploadAsync(originalClient, "snapshot.txt", payload, ct);
        var originalKey = HostObjectKey(originalFile);
        Assert.AreEqual(Convert.ToHexStringLower(SHA256.HashData(payload)), originalFile.ContentHash);

        HostFileResponse? lateFile = null;
        var restoredConnection = await DatabaseRecoveryBackup.RestoreAsync(provider, database, async () =>
        {
            using var s3 = originalStore.CreateAdminClient();
            using var originalObject = await s3.GetObjectAsync(originalStore.BucketName, originalKey, ct);
            await using (var archive = File.Create(storageSnapshot.ObjectPath))
                await originalObject.ResponseStream.CopyToAsync(archive, ct);
            await using (var archived = File.OpenRead(storageSnapshot.ObjectPath))
            {
                Assert.AreEqual(originalFile.SizeBytes, archived.Length);
                Assert.AreEqual(originalFile.ContentHash, Convert.ToHexStringLower(await SHA256.HashDataAsync(archived, ct)));
            }

            // 备份完成后在源环境提交新文件，用于区分恢复点和源库现状。
            lateFile = await UploadAsync(originalClient, "after-snapshot.txt", "备份点之后"u8.ToArray(), ct);
        }, ct);
        Assert.IsNotNull(lateFile);

        // 本地默认 Provider 中故意存在同键文件，恢复后的旧元数据仍必须绑定 S3。
        var local = Path.Combine(storageSnapshot.LocalRoot, originalKey.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(local)!);
        await File.WriteAllTextAsync(local, "independent local object", ct);
        var restoredSettings = StorageSettings(restoredStore);
        restoredSettings["Files:Storage:DefaultProviderKey"] = "local";
        restoredSettings["Files:Local:RootPath"] = storageSnapshot.LocalRoot;
        using var restored = new FullNetApiFactory(provider, restoredConnection, restoredSettings);
        using var restoredClient = restored.CreateClientForHost("localhost");
        await AuthenticateAsync(restoredClient, ct);
        var resource = $"/api/v1/files/host-files/{originalFile.Id:D}";
        Assert.AreEqual(originalFile, await restoredClient.GetFromJsonAsync<HostFileResponse>(resource, ct));
        using (var missing = await restoredClient.GetAsync(resource + "/content", ct))
        {
            Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);
            using var problem = JsonDocument.Parse(await missing.Content.ReadAsStringAsync(ct));
            Assert.AreEqual(FilesErrorCodes.FileNotFound, problem.RootElement.GetProperty("code").GetString());
        }

        using (var s3 = restoredStore.CreateAdminClient())
        await using (var archived = File.OpenRead(storageSnapshot.ObjectPath))
        {
            var upload = await s3.PutObjectAsync(new PutObjectRequest
            {
                BucketName = restoredStore.BucketName,
                Key = originalKey,
                ContentType = originalFile.ContentType,
                InputStream = archived
            }, ct);
            Assert.AreEqual(HttpStatusCode.OK, upload.HttpStatusCode);
        }
        CollectionAssert.AreEqual(payload, await restoredClient.GetByteArrayAsync(resource + "/content", ct));
        Assert.IsTrue(await originalStore.ObjectExistsAsync(HostObjectKey(lateFile)));
        Assert.IsFalse(await restoredStore.ObjectExistsAsync(HostObjectKey(lateFile)));
        using var postBackup = await restoredClient.GetAsync($"/api/v1/files/host-files/{lateFile.Id:D}", ct);
        Assert.AreEqual(HttpStatusCode.NotFound, postBackup.StatusCode);

        using var listOnly = restored.CreateClientForHost("localhost");
        listOnly.DefaultRequestHeaders.Authorization = new("Bearer",
            await restored.CreateHostAccessTokenAsync([HostFilePermissions.Read], ct));
        using var denied = await listOnly.GetAsync(resource + "/content", ct);
        Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    private static async Task AuthenticateAsync(HttpClient client, CancellationToken ct) =>
        client.DefaultRequestHeaders.Authorization = new("Bearer",
            await IntegrationTestAuthHelper.LoginAsHostUserAsync(client, "admin", cancellationToken: ct));

    private static async Task<HostFileResponse> UploadAsync(HttpClient caller, string name, byte[] payload, CancellationToken ct)
    {
        using var upload = new MultipartFormDataContent();
        var file = new ByteArrayContent(payload);
        file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        upload.Add(file, "file", name);
        using var response = await caller.PostAsync("/api/v1/files/host-files", upload, ct);
        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode, await response.Content.ReadAsStringAsync(ct));
        var result = await response.Content.ReadFromJsonAsync<HostFileResponse>(ct);
        Assert.IsNotNull(result);
        return result;
    }

    private static string HostObjectKey(HostFileResponse file) => string.Create(CultureInfo.InvariantCulture,
        $"host/{file.CreatedAtUtc:yyyy}/{file.CreatedAtUtc:MM}/{file.Id:N}");

    private static Dictionary<string, string?> StorageSettings(MinioTestEnvironment store)
    {
        var settings = new Dictionary<string, string?>(store.CreateNativeHostSettings());
        settings.Remove("Files:S3:AccessKeyId");
        settings.Remove("Files:S3:SecretAccessKey");
        return settings;
    }

    private sealed class MinioProcessCredentials : IDisposable
    {
        private readonly Dictionary<string, string?> _original = new();

        internal MinioProcessCredentials(MinioTestEnvironment store)
        {
            // 测试类串行执行。在测试进程内注入隔离容器的凭据，沿生产相同的解析入口读取。
            Set(S3FileStorageOptions.AccessKeyEnvironmentVariable, store.AccessKeyId);
            Set(S3FileStorageOptions.SecretKeyEnvironmentVariable, store.SecretAccessKey);
            Set(S3FileStorageOptions.SessionTokenEnvironmentVariable, null);
        }

        public void Dispose()
        {
            foreach (var (name, value) in _original)
                Environment.SetEnvironmentVariable(name, value);
        }

        private void Set(string name, string? value)
        {
            _original.Add(name, Environment.GetEnvironmentVariable(name));
            Environment.SetEnvironmentVariable(name, value);
        }
    }

    private sealed class RecoverySnapshot : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("fullnet-s3-recovery-");

        internal string ObjectPath => Path.Combine(_root.FullName, "object");
        internal string LocalRoot => Path.Combine(_root.FullName, "local");

        public void Dispose() => _root.Delete(recursive: true);
    }
}
