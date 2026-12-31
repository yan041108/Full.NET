using System.Reflection;
using System.Text;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;

Console.InputEncoding = new UTF8Encoding(false, true);
Console.OutputEncoding = new UTF8Encoding(false);

try
{
    var provider = args switch
    {
        ["PostgreSql"] => DatabaseProvider.PostgreSql,
        ["Oracle"] => DatabaseProvider.Oracle,
        _ => throw new ArgumentException()
    };
    using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(25));
    var token = budget.Token;
    var connectionString = await Console.In.ReadToEndAsync(token);
    if (connectionString.Length is 0 or > 16384) return 1;
    await using var connection = RelationalProvider.Create(provider, connectionString, nativeSql: true);
    await connection.OpenAsync(token);
    var resource = provider == DatabaseProvider.PostgreSql ? "postgresql.sql" : "oracle.sql";
    await using var query = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)!;
    using var reader = new StreamReader(query);
    await using var command = connection.CreateCommand();
    command.CommandText = await reader.ReadToEndAsync(token);
    command.CommandTimeout = 15;
    if (await command.ExecuteScalarAsync(token) is not string identity || identity.Length == 0) return 1;
    Console.WriteLine(identity);
    return 0;
}
catch (Exception)
{
    // 目标来自 Kubernetes Secret，驱动异常可能包含其连接参数。
    return 1;
}
