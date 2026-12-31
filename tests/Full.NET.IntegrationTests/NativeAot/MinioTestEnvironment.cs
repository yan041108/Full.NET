using Amazon;
using Amazon.S3;
using Amazon.S3.Model;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Full.NET.Modules.Files.Storage;

namespace Full.NET.IntegrationTests.NativeAot;

/// <summary>
/// 为 Native S3 E2E 启动真实 MinIO 容器；桶创建由测试基础设施完成，Native Host.Api 执行对象读写。
/// </summary>
internal sealed class MinioTestEnvironment : IAsyncDisposable
{
    // 上游 minio/minio 已停止在 Docker Hub 发布；CI 会收到 pull access denied。
    private const string DefaultMinioImage =
        "ghcr.io/coollabsio/minio:RELEASE.2025-10-15T17-29-55Z";
    private const string RootUser = "minioadmin";
    private const string RootPassword = "minioadmin";
    private const ushort ApiPort = 9000;

    private readonly IContainer _container;
    private readonly string _bucketName;

    private MinioTestEnvironment(IContainer container, string bucketName, Uri serviceUri)
    {
        _container = container;
        _bucketName = bucketName;
        ServiceUri = serviceUri;
    }

    public Uri ServiceUri { get; }

    public string BucketName => _bucketName;

    public string Region => "us-east-1";

    public string AccessKeyId => RootUser;

    public string SecretAccessKey => RootPassword;

    public static async Task<MinioTestEnvironment> StartAsync()
    {
        var image = Environment.GetEnvironmentVariable("FULLNET_MINIO_TEST_IMAGE");
        if (string.IsNullOrWhiteSpace(image))
        {
            image = DefaultMinioImage;
        }

        var container = new ContainerBuilder(image.Trim())
            .WithCreateParameterModifier(parameters =>
            {
                // 原生 Provider 验收只创建本轮实例，限额和回收归属在 create 前固定，避免占用共享任务资源。
                var limits = parameters.HostConfig ??= new();
                limits.Memory = 1L << 30;
                limits.MemorySwap = limits.Memory;
                limits.NanoCPUs = 1_000_000_000;
                if (SharedDatabaseFixture.BoundedContainers) SharedDatabaseFixture.ApplyBoundedOwnership(parameters.Labels);
            })
            .WithCommand("server", "/data", "--console-address", ":9001")
            .WithEnvironment("MINIO_ROOT_USER", RootUser)
            .WithEnvironment("MINIO_ROOT_PASSWORD", RootPassword)
            .WithPortBinding(ApiPort, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer()
                .UntilHttpRequestIsSucceeded(request => request
                    .ForPort(ApiPort)
                    .ForPath("/minio/health/ready")))
            .Build();
        await container.StartAsync().ConfigureAwait(false);

        var hostPort = container.GetMappedPublicPort(ApiPort);
        var dockerHost = Environment.GetEnvironmentVariable(
            "TESTCONTAINERS_HOST_OVERRIDE");
        var serviceHost = string.IsNullOrWhiteSpace(dockerHost)
            ? "127.0.0.1"
            : dockerHost.Trim();
        var serviceUri = new UriBuilder("http", serviceHost, hostPort).Uri;
        var bucketName = $"fullnet-native-aot-{Guid.NewGuid():N}".ToLowerInvariant();
        var environment = new MinioTestEnvironment(container, bucketName, serviceUri);
        await environment.EnsureBucketAsync().ConfigureAwait(false);
        return environment;
    }

    public IReadOnlyDictionary<string, string?> CreateNativeHostSettings()
    {
        return new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["Files:Storage:DefaultProviderKey"] = "s3",
            ["Files:S3:EndpointMode"] = "Custom",
            ["Files:S3:ServiceUrl"] = ServiceUri.ToString(),
            ["Files:S3:Region"] = Region,
            ["Files:S3:ForcePathStyle"] = "true",
            ["Files:S3:BucketName"] = BucketName,
            ["Files:S3:AllowInsecureServiceUrl"] = "true",
            ["Files:S3:AccessKeyId"] = AccessKeyId,
            ["Files:S3:SecretAccessKey"] = SecretAccessKey,
        };
    }

    public async Task<bool> ObjectExistsAsync(string objectKey)
    {
        using var client = CreateAdminClient();
        try
        {
            await client.GetObjectMetadataAsync(BucketName, objectKey).ConfigureAwait(false);
            return true;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    internal Dictionary<string, string?> CreateInProcessHostSettings()
    {
        var settings = new Dictionary<string, string?>(CreateNativeHostSettings());
        settings.Remove("Files:S3:AccessKeyId");
        settings.Remove("Files:S3:SecretAccessKey");
        return settings;
    }

    /// <summary>串行进程内验收沿运行时的环境变量入口注入隔离凭据。</summary>
    internal IDisposable UseProcessCredentials() => new ProcessCredentials(this);

    private sealed class ProcessCredentials : IDisposable
    {
        private readonly Dictionary<string, string?> _original = new();

        internal ProcessCredentials(MinioTestEnvironment store)
        {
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

    public async ValueTask DisposeAsync()
    {
        try
        {
            await PurgeBucketAsync().ConfigureAwait(false);
        }
        catch
        {
            // 清理失败不得泄露凭据；容器销毁仍会继续。
        }

        await _container.DisposeAsync().ConfigureAwait(false);
    }

    private async Task EnsureBucketAsync()
    {
        using var client = CreateAdminClient();
        await client.PutBucketAsync(new PutBucketRequest
        {
            BucketName = BucketName,
        }).ConfigureAwait(false);
    }

    private async Task PurgeBucketAsync()
    {
        using var client = CreateAdminClient();
        var list = await client.ListObjectsV2Async(new ListObjectsV2Request
        {
            BucketName = BucketName,
        }).ConfigureAwait(false);
        foreach (var item in list.S3Objects)
        {
            await client.DeleteObjectAsync(BucketName, item.Key).ConfigureAwait(false);
        }

        await client.DeleteBucketAsync(BucketName).ConfigureAwait(false);
    }

    internal AmazonS3Client CreateAdminClient()
    {
        var config = new AmazonS3Config
        {
            ServiceURL = ServiceUri.ToString(),
            ForcePathStyle = true,
            AuthenticationRegion = Region,
        };
        return new AmazonS3Client(AccessKeyId, SecretAccessKey, config);
    }
}
