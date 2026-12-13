using System.Globalization;
using System.Text;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;

Console.InputEncoding = new UTF8Encoding(false);
Console.OutputEncoding = new UTF8Encoding(false);

try
{
    if (args is not [var providerName, var host, var database, var portText, var schema]
        || !Enum.TryParse<DatabaseProvider>(providerName, ignoreCase: true, out var provider)
        || provider is not (DatabaseProvider.PostgreSql or DatabaseProvider.Oracle)
        || !int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out var port))
        return 1;

    var user = Environment.GetEnvironmentVariable("FULLNET_REPORTING_CUTOVER_USER");
    var password = Environment.GetEnvironmentVariable("FULLNET_REPORTING_CUTOVER_PASSWORD");
    if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(password)) return 1;

    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    var cancellationToken = timeout.Token;
    var query = (await Console.In.ReadToEndAsync(cancellationToken)).Trim().TrimEnd(';');
    if (query.Length == 0) return 1;

    await using var connection = RelationalProvider.CreateExternal(new(provider, host, port, database, user,
        password, TrustServerCertificate: false, ConnectionTimeoutSeconds: 10, ApplicationName: "fullnet-reporting-cutover"));
    await connection.OpenAsync(cancellationToken);

    if (provider == DatabaseProvider.Oracle)
    {
        // 允许独立只读账号查询显式选定的应用 schema。
        if (schema.Length is 0 or > 128 || !char.IsAsciiLetterUpper(schema[0])
            || schema.Any(character => !char.IsAsciiLetterUpper(character) && !char.IsAsciiDigit(character) && character != '_'))
            return 1;

        await using var setSchema = connection.CreateCommand();
        setSchema.CommandText = $"ALTER SESSION SET CURRENT_SCHEMA = {schema}";
        setSchema.CommandTimeout = 15;
        await setSchema.ExecuteNonQueryAsync(cancellationToken);
    }

    await using var command = connection.CreateCommand();
    command.CommandText = query;
    command.CommandTimeout = 15;
    await using var reader = await command.ExecuteReaderAsync(cancellationToken);
    if (reader.FieldCount != 1) return 1;
    while (await reader.ReadAsync(cancellationToken))
        Console.WriteLine(Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture));
    return 0;
}
catch (Exception)
{
    // 不输出驱动异常、目标地址、SQL 或凭据。调用方检查退出码后才采纳结果。
    return 1;
}
