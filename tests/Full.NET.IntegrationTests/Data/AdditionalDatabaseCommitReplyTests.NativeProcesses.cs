using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Docker.DotNet;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Full.NET.IntegrationTests.Api;
using Npgsql;

namespace Full.NET.IntegrationTests.Data;

public sealed partial class AdditionalDatabaseCommitReplyTests
{
#if FULLNET_TEST_POSTGRES_HA_NATIVE
    /// <summary>使用已经核验过的 Linux 原生发布产物，在 PostgreSQL 停主期间保留两个真实宿主进程。</summary>
    [TestMethod]
    [TestCategory("RequiresDocker")]
    [TestCategory("NativeAot")]
    public Task PostgreSql_native_api_and_worker_reconcile_requests_across_failover() =>
        RunPostgreSqlFailoverAsync(PostgreSqlFault.StopPrimary, HostScenario.NativeProcesses);

    /// <summary>用 JIT API 独立验证原生 Worker 能在数据库选主后继续领取旧事件。</summary>
    [TestMethod]
    [TestCategory("RequiresDocker")]
    [TestCategory("NativeAot")]
    public Task PostgreSql_jit_api_and_native_worker_reconcile_requests_across_failover() =>
        RunPostgreSqlFailoverAsync(PostgreSqlFault.StopPrimary, HostScenario.NativeWorker);
#endif

    private sealed partial class PostgreSqlHosts
    {
        private const int NativeHttpPort = 8080;
        private const string NativeRedis = "ha-native-redis:6379";
        private IContainer? _nativeRedis;
        private IContainer? _nativeApi;
        private IContainer? _nativeWorker;
        private long _nativeApiPid;
        private long _nativeWorkerPid;
        private string? _nativeApiExecutable;
        private string? _nativeWorkerExecutable;
        private readonly string _nativeLogs = Path.Combine(Path.GetTempPath(), "fullnet-native-pg-ha-" + Guid.NewGuid().ToString("N"));

        private async Task<string> StartNativeRedisAsync(CancellationToken token)
        {
            if (UsesNativeApi) _nativeApiExecutable = ReadNativeExecutable("api", "Full.NET.Host.Api", "latest.json");
            _nativeWorkerExecutable = ReadNativeExecutable("worker", "Full.NET.Host.Worker", "latest-worker.json");
            _nativeRedis = new ContainerBuilder("redis:8.6").WithNetwork(network)
                .WithNetworkAliases("ha-native-redis").WithPortBinding(6379, true)
                .WithCreateParameterModifier(p => p.HostConfig!.PortBindings["6379/tcp"][0].HostIP = "127.0.0.1")
                .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(6379))
                .Build();
            await _nativeRedis.StartAsync(token);
            return $"127.0.0.1:{_nativeRedis.GetMappedPublicPort(6379)}";
        }

        private async Task StartNativeApiAsync(string username, CancellationToken token)
        {
            const string archiveRoot = "/tmp/archives";
            _nativeApi = NativeHost(_nativeApiExecutable!, "ha-native-api", poolSize: 4)
                .WithEnvironment("Identity__AllowDevelopmentEphemeralSigningKey", "true")
                .WithEnvironment("Identity__RequireSecureCookies", "false")
                .WithEnvironment("Identity__LoginRateLimitPermitLimitPerMinute", "1000")
                .WithEnvironment("Identity__AllowedOrigins__0", "http://localhost")
                .WithEnvironment("Tenancy__HostDomains__0", "localhost")
                .WithEnvironment("CodeGeneration__Artifacts__RootDirectory", archiveRoot)
                // 在原生进程启动前提供独立归档目录，容器移除时自动回收。
                .WithCreateParameterModifier(p => p.HostConfig!.Tmpfs = new Dictionary<string, string>
                {
                    [archiveRoot] = "rw,size=16777216,mode=1777,nosuid,nodev,noexec"
                })
                .Build();
            await _nativeApi.StartAsync(token);
            _nativeApiPid = await AssertNativeProcessAsync(_nativeApi, expectedPid: null, token);
            _client = NativeClient(_nativeApi);
            _client.DefaultRequestHeaders.Authorization = new("Bearer",
                await IntegrationTestAuthHelper.LoginAsHostUserAsync(_client, username, cancellationToken: token));
        }

        private async Task StartNativeWorkerAsync(CancellationToken token)
        {
            _nativeWorker = NativeHost(_nativeWorkerExecutable!, "ha-native-worker", poolSize: 20)
                .WithEnvironment("Messaging__Worker__Mode", "LegacyPolling")
                .WithEnvironment("OutboxWorker__PollMilliseconds", "250")
                .WithEnvironment("OutboxWorker__MaximumIdlePollMilliseconds", "1000")
                .Build();
            await _nativeWorker.StartAsync(token);
            _nativeWorkerPid = await AssertNativeProcessAsync(_nativeWorker, expectedPid: null, token);
            _workerHealth = NativeClient(_nativeWorker);
            if (UsesNativeApi) Assert.AreNotEqual(_nativeApiPid, _nativeWorkerPid);
            Assert.AreEqual(HttpStatusCode.OK, await WorkerHealthAsync("ready", token));
        }

        private ContainerBuilder NativeHost(string executable, string application, int poolSize)
        {
            // 宿主与 Redis、数据库使用专用容器网络，应用二进制以只读方式挂载，由容器直接执行。
            var database = new NpgsqlConnectionStringBuilder(networkConnection)
                { ApplicationName = application, MaxPoolSize = poolSize };
            return new ContainerBuilder("mcr.microsoft.com/dotnet/runtime-deps:11.0.0")
                .WithNetwork(network).WithWorkingDirectory("/app")
                .WithBindMount(Path.GetDirectoryName(executable)!, "/app", AccessMode.ReadOnly)
                .WithEntrypoint("/app/" + Path.GetFileName(executable))
                .WithEnvironment("DOTNET_ENVIRONMENT", "Testing")
                .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Testing")
                .WithEnvironment("ASPNETCORE_CONTENTROOT", "/app")
                .WithEnvironment("ASPNETCORE_URLS", $"http://0.0.0.0:{NativeHttpPort}")
                .WithEnvironment("Database__Provider", "PostgreSql")
                .WithEnvironment("Database__ConnectionString", database.ConnectionString)
                .WithEnvironment("Cache__RedisConnectionString", NativeRedis)
                .WithEnvironment("ConnectionStrings__redis", NativeRedis)
                .WithEnvironment("Realtime__RedisBackplaneConnectionString", NativeRedis)
                .WithEnvironment("Realtime__AllowSharedRedisInDevelopment", "true")
                .WithEnvironment("Realtime__Enabled", "false")
                .WithEnvironment("Files__Local__RootPath", "/tmp/files")
                .WithEnvironment("DataProtection__KeyRingPath", "/tmp/keys")
                .WithPortBinding(NativeHttpPort, true)
                .WithCreateParameterModifier(p =>
                {
                    p.HostConfig!.PortBindings[$"{NativeHttpPort}/tcp"][0].HostIP = "127.0.0.1";
                    p.HostConfig.Memory = 1L << 30;
                    p.HostConfig.MemorySwap = p.HostConfig.Memory;
                    p.HostConfig.NanoCPUs = 1_000_000_000;
                })
                .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(
                    request => request.ForPort(NativeHttpPort).ForPath("/health/ready")));
        }

        private static HttpClient NativeClient(IContainer host)
        {
            var client = new HttpClient { BaseAddress = new($"http://127.0.0.1:{host.GetMappedPublicPort(NativeHttpPort)}/") };
            client.DefaultRequestHeaders.Host = "localhost";
            return client;
        }

        private static async Task<long> AssertNativeProcessAsync(IContainer host, long? expectedPid, CancellationToken token)
        {
            using var docker = TestcontainersSettings.OS.DockerEndpointAuthConfig.GetDockerClientBuilder().Build();
            var state = await docker.Containers.InspectContainerAsync(host.Id, token);
            Assert.IsNotNull(state.State);
            Assert.IsTrue(state.State.Running, $"{host.Name} 已退出，退出码 {state.State.ExitCode}。");
            Assert.IsTrue(state.State.Pid > 0);
            Assert.AreEqual(0L, state.RestartCount);
            if (expectedPid is long pid) Assert.AreEqual(pid, state.State.Pid, $"{host.Name} 的进程发生重启。");
            return state.State.Pid;
        }

        private async Task AssertNativeLogsAsync(CancellationToken token)
        {
            foreach (var host in new[] { _nativeApi, _nativeWorker }.OfType<IContainer>())
            {
                var (stdout, stderr) = await host.GetLogsAsync(ct: token);
                foreach (var marker in new[] { "MissingMethodException", "TypeInitializationException", "JsonSerializerIsReflectionDisabled", "IL3050", "IL2026" })
                {
                    Assert.IsFalse(stdout.Contains(marker, StringComparison.Ordinal) || stderr.Contains(marker, StringComparison.Ordinal),
                        $"{host.Name} 出现 {marker}，日志目录 {_nativeLogs}。");
                }
            }
        }

        private async Task StopNativeProcessesAsync()
        {
            _workerHealth?.Dispose();
            try { await SaveLogsAndDisposeAsync(_nativeWorker, "worker"); }
            finally
            {
                try
                {
                    if (_apiProcess is not null) await _apiProcess.DisposeAsync();
                    else await SaveLogsAndDisposeAsync(_nativeApi, "api");
                }
                finally { if (_nativeRedis is not null) await _nativeRedis.DisposeAsync(); }
            }
        }

        private async Task SaveLogsAndDisposeAsync(IContainer? host, string role)
        {
            if (host is null) return;
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                await host.StopAsync(deadline.Token);
                var (stdout, stderr) = await host.GetLogsAsync(ct: deadline.Token);
                Directory.CreateDirectory(_nativeLogs);
                await File.WriteAllTextAsync(Path.Combine(_nativeLogs, role + ".log"), stdout + Environment.NewLine + stderr);
                Console.WriteLine($"Native {role} 日志目录 {_nativeLogs}。");
            }
            catch (Exception error) when (error is DockerApiException or InvalidOperationException or OperationCanceledException)
            {
                Console.WriteLine($"Native {role} 诊断收集未完成，原因 {error.GetType().Name}。");
            }
            finally { await host.DisposeAsync(); }
        }

        private static string ReadNativeExecutable(string role, string executableName, string manifestName)
        {
            var directory = Environment.GetEnvironmentVariable("FULLNET_TEST_POSTGRES_HA_NATIVE_OUTPUT");
            Assert.IsFalse(string.IsNullOrWhiteSpace(directory), "请提供 Native 发布目录 FULLNET_TEST_POSTGRES_HA_NATIVE_OUTPUT。");
            var root = Path.GetFullPath(directory);
            using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, manifestName)));
            var manifest = json.RootElement;
            Assert.AreEqual(2, manifest.GetProperty("schemaVersion").GetInt32());
            Assert.AreEqual(role, manifest.GetProperty("host").GetString());
            Assert.AreEqual("linux-x64", manifest.GetProperty("runtimeIdentifier").GetString());
            foreach (var property in new[] { "managedInputsVerified", "nativeInputsUnchanged", "managedArtifactsUnchanged", "headUnchanged", "toolingInputsUnchanged" })
                Assert.IsTrue(manifest.GetProperty(property).GetBoolean(), property);
            var executable = Path.GetFullPath(manifest.GetProperty("executable").GetString()!);
            var relative = Path.GetRelativePath(root, executable).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            Assert.IsTrue(relative.Length == 3 && relative[0].StartsWith(role + "-", StringComparison.Ordinal)
                && relative[1] == "publish" && relative[2] == executableName);
            using var file = File.OpenRead(executable);
            Span<byte> header = stackalloc byte[4];
            file.ReadExactly(header);
            Assert.IsTrue(header.SequenceEqual(new byte[] { 0x7f, 0x45, 0x4c, 0x46 }), executableName);
            file.Position = 0;
            var digest = Convert.ToHexStringLower(SHA256.HashData(file));
            Assert.AreEqual(manifest.GetProperty("sha256").GetString(), digest);
            Console.WriteLine($"Native {role} ELF SHA256 {digest}。");
            return executable;
        }
    }
}
