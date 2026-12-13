using System.Text.Json;
using Full.NET.Data.Abstractions;
using Microsoft.Data.SqlClient;
using MySqlConnector;

namespace Full.NET.Benchmarks.Kafka;

/// <summary>
/// 从 deploy/messaging 冻结模板生成容量 Connector 配置。
/// </summary>
public static class KafkaCapacityConnectorTemplateFactory
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<IReadOnlyDictionary<string, string>> CreateConfigAsync(
        DatabaseProvider provider,
        string connectionString,
        KafkaCapacityConnectConfiguration connect,
        string kafkaBootstrapServers,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connect);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(kafkaBootstrapServers);
        return provider switch
        {
            DatabaseProvider.SqlServer => await CreateSqlServerConfigAsync(
                connectionString,
                connect.DatabaseHostGateway,
                kafkaBootstrapServers,
                cancellationToken).ConfigureAwait(false),
            DatabaseProvider.MySql => await CreateMySqlConfigAsync(
                connectionString,
                connect,
                kafkaBootstrapServers,
                cancellationToken).ConfigureAwait(false),
            DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => await CreateCaptureConfigAsync(
                provider, connectionString, connect, kafkaBootstrapServers, cancellationToken).ConfigureAwait(false),
            _ => throw new InvalidDataException("database_provider_unsupported"),
        };
    }

    public static string ResolveCdcTopicName(string messageType) =>
        $"fullnet.capacity.cdc.{messageType}";

    public static string BuildConnectorName(string prefix, string runId) =>
        $"{prefix}-{KafkaCapacityFingerprint.Sha256(runId)[..12]}";

    private static async Task<IReadOnlyDictionary<string, string>> CreateSqlServerConfigAsync(
        string connectionString,
        string hostGateway,
        string kafkaBootstrapServers,
        CancellationToken cancellationToken)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        var template = await LoadTemplateAsync(
                "sqlserver-outbox-capacity.json",
                cancellationToken)
            .ConfigureAwait(false);
        var replacements = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["FULLNET_SQLSERVER_HOST"] = hostGateway,
            ["FULLNET_SQLSERVER_PORT"] = builder.DataSource.Contains(',')
                ? builder.DataSource.Split(',', 2)[1]
                : "1433",
            ["FULLNET_SQLSERVER_USER"] = builder.UserID,
            ["FULLNET_SQLSERVER_PASSWORD"] = builder.Password,
            ["FULLNET_SQLSERVER_DATABASE"] = builder.InitialCatalog,
            ["FULLNET_KAFKA_BOOTSTRAP_SERVERS"] = kafkaBootstrapServers,
        };
        return Substitute(template.Config, replacements);
    }

    private static async Task<IReadOnlyDictionary<string, string>> CreateMySqlConfigAsync(
        string connectionString,
        KafkaCapacityConnectConfiguration connect,
        string kafkaBootstrapServers,
        CancellationToken cancellationToken)
    {
        var builder = new MySqlConnectionStringBuilder(connectionString);
        var template = await LoadTemplateAsync(
                "mysql-outbox-capacity.json",
                cancellationToken)
            .ConfigureAwait(false);
        var port = builder.Port > 0 ? builder.Port : 3306;
        var connectorUser = string.IsNullOrWhiteSpace(connect.MySqlConnectorUser)
            ? builder.UserID
            : connect.MySqlConnectorUser;
        var connectorPassword = connect.MySqlConnectorPassword ?? builder.Password;
        var replacements = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["FULLNET_MYSQL_HOST"] = connect.DatabaseHostGateway,
            ["FULLNET_MYSQL_PORT"] = port.ToString(
                System.Globalization.CultureInfo.InvariantCulture),
            ["FULLNET_MYSQL_USER"] = connectorUser,
            ["FULLNET_MYSQL_PASSWORD"] = connectorPassword,
            ["FULLNET_MYSQL_DATABASE"] = builder.Database,
            ["FULLNET_KAFKA_BOOTSTRAP_SERVERS"] = kafkaBootstrapServers,
        };
        return Substitute(template.Config, replacements);
    }

    private static async Task<IReadOnlyDictionary<string, string>> CreateCaptureConfigAsync(
        DatabaseProvider provider, string connectionString, KafkaCapacityConnectConfiguration connect,
        string kafkaBootstrapServers, CancellationToken cancellationToken)
    {
        // 只允许单个明确的命名空间，避免把搜索路径或通配符当作捕获正则。
        static string Identifier(string? value) => !string.IsNullOrWhiteSpace(value)
            && char.IsAsciiLetter(value[0]) && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')
            ? value : throw new InvalidDataException("capture_identifier_invalid");
        if (string.IsNullOrWhiteSpace(connect.CaptureUser) || string.IsNullOrWhiteSpace(connect.CapturePassword))
            throw new InvalidDataException("capture_credentials_required");
        var pg = provider == DatabaseProvider.PostgreSql;
        var prefix = pg ? "FULLNET_POSTGRESQL_" : "FULLNET_ORACLE_";
        var replacements = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [prefix + "HOST"] = connect.DatabaseHostGateway,
            [prefix + "USER"] = connect.CaptureUser,
            [prefix + "PASSWORD"] = connect.CapturePassword,
            ["FULLNET_KAFKA_BOOTSTRAP_SERVERS"] = kafkaBootstrapServers
        };
        if (pg)
        {
            var builder = new Npgsql.NpgsqlConnectionStringBuilder(connectionString);
            replacements[prefix + "PORT"] = builder.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
            replacements[prefix + "DATABASE"] = Identifier(builder.Database);
            replacements[prefix + "SCHEMA"] = Identifier(builder.SearchPath ?? "public").ToLowerInvariant();
            replacements[prefix + "SLOT"] = Identifier(connect.PostgreSqlSlot);
            replacements[prefix + "PUBLICATION"] = Identifier(connect.PostgreSqlPublication);
        }
        else
        {
            var builder = new Oracle.ManagedDataAccess.Client.OracleConnectionStringBuilder(connectionString);
            // 容量环境使用独立 PDB 的 Easy Connect 地址，拒绝猜测 TNS 别名的端口与库名。
            if (!Uri.TryCreate("tcp://" + builder.DataSource.TrimStart('/'), UriKind.Absolute, out var endpoint)
                || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.UserInfo.Length != 0)
                throw new InvalidDataException("capture_endpoint_invalid");
            replacements[prefix + "PORT"] = endpoint.IsDefaultPort ? "1521" : endpoint.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
            replacements[prefix + "DATABASE"] = Identifier(connect.OracleContainerDatabase);
            replacements[prefix + "PDB"] = Identifier(endpoint.AbsolutePath.TrimStart('/')).ToUpperInvariant();
            replacements[prefix + "SCHEMA"] = Identifier(builder.UserID).ToUpperInvariant();
        }
        var template = await LoadTemplateAsync(pg ? "postgresql-outbox-capacity.json" : "oracle-outbox-capacity.json",
            cancellationToken).ConfigureAwait(false);
        return Substitute(template.Config, replacements);
    }

    private static async Task<ConnectorTemplateDocument> LoadTemplateAsync(
        string templateName,
        CancellationToken cancellationToken)
    {
        // 与程序集一起冻结既定部署模板，禁止从运行目录猜测仓库位置或加载另一版本的配置。
        await using var stream = typeof(KafkaCapacityConnectorTemplateFactory).Assembly.GetManifestResourceStream(
            "Full.NET.Benchmarks.Kafka.Connectors." + templateName)
            ?? throw new InvalidDataException("connector_template_resource_missing");
        return await JsonSerializer.DeserializeAsync<ConnectorTemplateDocument>(
                stream,
                JsonOptions,
                cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidDataException("Connector template is invalid.");
    }

    private static IReadOnlyDictionary<string, string> Substitute(
        IReadOnlyDictionary<string, string> template,
        IReadOnlyDictionary<string, string> replacements)
    {
        var resolved = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in template)
        {
            var resolvedValue = value;
            foreach (var (placeholder, replacement) in replacements)
            {
                resolvedValue = resolvedValue.Replace(
                    "${" + placeholder + "}",
                    replacement,
                    StringComparison.Ordinal);
            }

            resolved[key] = resolvedValue;
        }

        return resolved;
    }

    private sealed class ConnectorTemplateDocument
    {
        public Dictionary<string, string> Config { get; init; } = [];
    }
}
