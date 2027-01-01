using System.Security.Cryptography;
using System.Text;
using Full.NET.Data.Abstractions;
using MySqlConnector;

namespace Full.NET.Data.MySql;

/// <summary>业务探针和 Migrator 共用的步骤清单，不包含可执行迁移 SQL。</summary>
internal sealed record DistributedScript(string Name, string Hash, int StepCount)
{
    /// <summary>先按初建脚本裁剪基线，再按提供程序顺序追加增量；跨预设外键必须拒绝。</summary>
    internal static DistributedScript[] Read(DatabaseProvider provider, HashSet<string>? selected)
    {
        var names = DatabaseSchemaRequirements.ProviderScripts(provider, selected);
        using var reader = new StreamReader(typeof(DistributedScript).Assembly
            .GetManifestResourceStream($"Full.NET.Data.MySql.{provider}.steps")
            ?? throw new InvalidOperationException("缺少分布式迁移步骤清单。"));
        var files = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string>? current = null;
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                current = [];
                if (!files.TryAdd(line[1..^1], current)) throw new InvalidOperationException("迁移清单包含重复脚本。");
                continue;
            }
            if (current == null) throw new InvalidOperationException("迁移清单缺少脚本名。");
            var fields = line.Split(' ');
            if (fields.Length is < 1 or > 3 || fields[0].Length != 64)
                throw new InvalidOperationException("迁移清单格式不正确。");
            if (selected != null && fields.Length > 1)
            {
                if (!selected.Contains(fields[1])) continue;
                if (fields.Length == 3 && !selected.Contains(fields[2]))
                    throw new InvalidOperationException("预设缺少外键依赖。");
            }
            current.Add(fields[0]);
        }

        var prefix = $"Full.NET.Migrations.DbUp.Migrations.{provider}.";
        return names.Select((name, index) =>
        {
            var file = index == 0 ? $"{provider}.sql" : name[prefix.Length..];
            if (!files.TryGetValue(file, out var hashes) || hashes.Count == 0)
                throw new InvalidOperationException("迁移清单缺少脚本步骤。");
            return new DistributedScript(name, Digest(string.Concat(hashes)), hashes.Count);
        }).ToArray();
    }

    // 定长十六进制摘要按执行顺序拼接，预设投影不需要向 API 发布 SQL 原文。
    internal static string Digest(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    /// <summary>只有所有脚本按序完成且无在途持有者，才允许使用此会话。业务连接在同一查询核对 UUID 契约。</summary>
    internal static async Task<bool> IsReadyAsync(MySqlCommand command, DistributedScript[] expected,
        CancellationToken token, bool verifyUuidContract = false)
    {
        command.CommandText = verifyUuidContract
            ? """
              SELECT ScriptNumber, ScriptName, ScriptHash, CompletedSteps, ExecutorId,
                  (SELECT SchemaMode FROM fn_uuid_contract_state WHERE Id=1)
              FROM SchemaVersions ORDER BY ScriptNumber
              """
            : "SELECT ScriptNumber, ScriptName, ScriptHash, CompletedSteps, ExecutorId FROM SchemaVersions ORDER BY ScriptNumber";
        await using var reader = await command.ExecuteReaderAsync(token);
        var hasRow = await reader.ReadAsync(token);
        if (verifyUuidContract && (!hasRow || reader.IsDBNull(5) || reader.GetString(5) != "Binary16"))
            return false;

        foreach (var (index, script) in expected.Index())
        {
            if (!hasRow || reader.GetInt32(0) != index || reader.GetString(1) != script.Name
                || reader.GetString(2) != script.Hash || reader.GetInt32(3) != script.StepCount || !reader.IsDBNull(4))
                return false;
            hasRow = await reader.ReadAsync(token);
        }

        return !hasRow;
    }
}
