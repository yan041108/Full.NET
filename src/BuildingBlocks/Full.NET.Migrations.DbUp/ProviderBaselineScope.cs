using System.Text.RegularExpressions;

namespace Full.NET.Migrations.DbUp;

/// <summary>按初建脚本归属投影冻结基线。只接受已审核的语句类别，避免未知对象落入精简部署。</summary>
internal static class ProviderBaselineScope
{
    /// <summary>按冻结清单选择内置基线或修复脚本中的对象及其依赖，不重排语句。</summary>
    /// <param name="sql">使用基线约定分隔的内置脚本文本，不接受用户提供的任意 SQL。</param>
    /// <param name="selected">已冻结的初建脚本名称集合，对象按其初建脚本归属筛选。</param>
    /// <returns>保留脚本首行和原始执行顺序的精简 SQL。</returns>
    /// <exception cref="InvalidOperationException">发现未知对象、未配对的索引替换，或选中的外键引用了未选对象。</exception>
    internal static string Select(string sql, HashSet<string> selected)
    {
        using var reader = new StreamReader(typeof(ProviderBaselineScope).Assembly
            .GetManifestResourceStream("Full.NET.Migrations.DbUp.Baselines.TableOwners.txt")!);
        var owners = reader.ReadToEnd().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' ')).ToDictionary(parts => parts[0], parts => parts[1], StringComparer.Ordinal);
        var output = new System.Text.StringBuilder();
        var start = sql.IndexOf('\n') + 1;
        output.Append(sql.AsSpan(0, start));
        var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var statement in sql[start..].Split(";\n", StringSplitOptions.RemoveEmptyEntries))
        {
            if (!statement.StartsWith("CREATE EXTENSION ", StringComparison.Ordinal))
            {
                var table = Regex.Match(statement,
                    @"^(?:CREATE TABLE|CREATE (?:UNIQUE )?INDEX \w+ ON|ALTER TABLE|COMMENT ON (?:TABLE|COLUMN)|INSERT INTO|CREATE TRIGGER \w+ BEFORE UPDATE ON) `?(fn_\w+)\b").Groups[1].Value;
                if (statement.StartsWith("CREATE PROCEDURE fn_messaging_lock_producer(", StringComparison.Ordinal))
                    table = "fn_messaging_stream_ownership";
                // PostgreSQL 的 DROP INDEX 不带表名。只接受同脚本已先建替代索引的旧名称，二者按同一张表裁剪。
                var replacement = Regex.Match(statement, @"^CREATE UNIQUE INDEX (\w+)_Active ON ");
                if (replacement.Success) replacements.Add(replacement.Groups[1].Value, table);
                if (statement.StartsWith("DROP INDEX ", StringComparison.Ordinal)
                    && !replacements.Remove(statement["DROP INDEX ".Length..], out table))
                    throw new InvalidOperationException("未找到待移除索引的替代索引。");
                if (!owners.TryGetValue(table, out var owner))
                    throw new InvalidOperationException($"预设基线包含未登记的对象 {table}。");
                if (!selected.Contains(owner)) continue;
                if (statement.StartsWith("ALTER TABLE ", StringComparison.Ordinal)
                    && !statement.StartsWith($"ALTER TABLE {table} DROP CONSTRAINT ", StringComparison.Ordinal))
                {
                    var referenced = Regex.Match(statement, @" REFERENCES `?(fn_\w+)").Groups[1].Value;
                    if (!owners.TryGetValue(referenced, out var referencedOwner) || !selected.Contains(referencedOwner))
                        throw new InvalidOperationException($"预设缺少 {table} 所需对象 {referenced}。");
                }
            }
            output.Append(statement).Append(";\n");
        }
        return output.ToString();
    }
}
