using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;
using Oracle.ManagedDataAccess.Client;

namespace Full.NET.IntegrationTests.Messaging;

/// <summary>调用部署生成器，注册前仅用隔离夹具填充连接占位符。</summary>
internal static class RenderedCdcConnectorTestSupport
{
    internal static async Task<(Dictionary<string, string> Formal, Dictionary<string, string> Shadow)> RenderAsync(
        DatabaseOptions options,
        CdcDebeziumPipelineEnvironment pipeline,
        OracleLogMinerCutoverFixture? oracle,
        string sourceDatabase,
        string formalName,
        string shadowName,
        string eventType,
        string formalTopic,
        string shadowTopic)
    {
        var connection = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["database.hostname"] = pipeline.HostGateway
        };
        string? schema = null;
        switch (options.Provider)
        {
            case DatabaseProvider.SqlServer:
                var sql = new SqlConnectionStringBuilder(options.ConnectionString);
                connection["database.port"] = sql.DataSource.Split(',', 2)[1];
                connection["database.user"] = sql.UserID;
                connection["database.password"] = sql.Password;
                break;
            case DatabaseProvider.MySql:
                var mySql = new MySqlConnectionStringBuilder(options.ConnectionString);
                connection["database.port"] = mySql.Port.ToString(CultureInfo.InvariantCulture);
                connection["database.user"] = "root";
                connection["database.password"] = SharedDatabaseFixture.MySqlRootPassword;
                break;
            case DatabaseProvider.PostgreSql:
                var postgres = new NpgsqlConnectionStringBuilder(options.ConnectionString);
                schema = "public";
                connection["database.port"] = postgres.Port.ToString(CultureInfo.InvariantCulture);
                connection["database.user"] = postgres.Username!;
                connection["database.password"] = postgres.Password!;
                break;
            case DatabaseProvider.Oracle when oracle is not null:
                var source = new OracleConnectionStringBuilder(oracle.ConnectionString);
                schema = source.UserID;
                connection["database.port"] = new Uri("tcp://" + source.DataSource).Port.ToString(CultureInfo.InvariantCulture);
                connection["database.user"] = OracleLogMinerCutoverFixture.CaptureUser;
                connection["database.password"] = oracle.CapturePassword;
                connection["database.dbname"] = OracleLogMinerCutoverFixture.ContainerDatabase;
                break;
            default:
                throw new InvalidOperationException("当前数据库缺少受控切流连接夹具。");
        }
        if (options.Provider != DatabaseProvider.PostgreSql)
            connection["schema.history.internal.kafka.bootstrap.servers"] = pipeline.InternalKafkaBootstrapServers;

        // 生成器只接收流身份，测试数据库的账号和口令留在当前测试进程中。
        var spec = new
        {
            databaseProvider = options.Provider.ToString(),
            sourceDatabaseName = sourceDatabase,
            sourceSchemaName = schema,
            eventType,
            schemaVersion = 1,
            formal = Stream(formalName, formalTopic, "formal", serverId: 1840172602),
            shadow = Stream(shadowName, shadowTopic, "shadow", serverId: 1840172601)
        };
        using var document = JsonDocument.Parse(await RunRendererAsync(JsonSerializer.Serialize(spec)));
        var output = document.RootElement;
        return (BindConnection(output.GetProperty("formal"), formalName), BindConnection(output.GetProperty("shadow"), shadowName));

        Dictionary<string, string> BindConnection(JsonElement connector, string expectedName)
        {
            Assert.AreEqual(expectedName, connector.GetProperty("name").GetString());
            var config = connector.GetProperty("config").EnumerateObject()
                .ToDictionary(property => property.Name, property => property.Value.GetString()!, StringComparer.Ordinal);
            foreach (var (key, value) in connection)
            {
                Assert.IsTrue(config.TryGetValue(key, out var placeholder) && placeholder.StartsWith("${FULLNET_", StringComparison.Ordinal),
                    $"{key} 必须由隔离测试夹具提供。");
                config[key] = value;
            }
            Assert.IsFalse(config.Values.Any(value => value.Contains("${FULLNET_", StringComparison.Ordinal)),
                "真实注册前必须解析测试连接占位符。");
            if (options.Provider == DatabaseProvider.MySql)
                // 隔离库已完成迁移，初始化无需锁定表元数据。
                config["snapshot.locking.mode"] = "none";
            if (options.Provider == DatabaseProvider.SqlServer)
                config["database.trustServerCertificate"] = "true";
            return config;
        }
    }

    private static object Stream(string connectorName, string topicName, string role, long serverId) => new
    {
        connectorName,
        topicName,
        topicPrefix = connectorName + ".source",
        slotName = $"fullnet_{role}_slot",
        publicationName = $"fullnet_{role}_pub",
        serverId
    };

    private static async Task<string> RunRendererAsync(string spec)
    {
        var input = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(input, spec);
            var repository = FullNetApiFactory.FindRepositoryRoot();
            var command = new ProcessStartInfo("node")
            {
                WorkingDirectory = repository,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            command.ArgumentList.Add(Path.Combine(repository, "eng/deploy/Render-FullNetCdcStream.mjs"));
            command.ArgumentList.Add(input);
            using var process = Process.Start(command)
                ?? throw new InvalidOperationException("无法启动 CDC 配置生成器。");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
                Assert.AreEqual(0, process.ExitCode, await error);
                return await output;
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }
            }
        }
        finally
        {
            File.Delete(input);
        }
    }
}
