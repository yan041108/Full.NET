using System.Text.RegularExpressions;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using MySqlConnector;

namespace Full.NET.Migrations.DbUp;

/// <summary>用于 TiDB 与 OceanBase 的非事务 DDL 迁移。每条语句单独取得执行权，未知结果禁止自动重放。</summary>
internal static class DistributedBaseline
{
    private sealed record Script(string Name, string Hash, string[] Steps);

    /// <summary>校验全部资源后，在同一已验证的物理连接上依序安装基线和增量。</summary>
    internal static async Task<MigrationResult> ApplyAsync(DatabaseOptions options, HashSet<string>? selected, CancellationToken token)
    {
        if (options.MySqlGuidStorageMode != MySqlGuidStorageMode.Binary16 || options.CommandTimeoutSeconds <= 0)
            throw new InvalidOperationException("分布式主库迁移要求 Binary16 和正数超时。");
        var scripts = await LoadAsync(options.Provider, selected, token);
        var settings = new MySqlConnectionStringBuilder(MySqlConnectionStringPolicy.Create(
            options.ConnectionString, options.MySqlGuidStorageMode, allowUserVariables: false));
        if (string.IsNullOrWhiteSpace(settings.Database))
            throw new InvalidOperationException("必须指定独立的目标数据库。");

        await using var connection = new MySqlConnection(settings.ConnectionString);
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandTimeout = options.CommandTimeoutSeconds;
        await MySqlServerIdentity.VerifyTargetAsync(command, options, settings.Database, token);
        // 执行权必须在发送 DDL 前独立提交，不能依赖服务端默认事务设置。
        command.CommandText = "SET SESSION time_zone = '+00:00', SESSION autocommit = 1, SESSION foreign_key_checks = 1";
        await command.ExecuteNonQueryAsync(token);

        command.CommandText = """
            SELECT COUNT(*) FROM information_schema.TABLES
            WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='SchemaVersions'
            """;
        if (Convert.ToInt64(await command.ExecuteScalarAsync(token)) == 0)
        {
            command.CommandText = """
                SELECT (SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE())
                     + (SELECT COUNT(*) FROM information_schema.ROUTINES WHERE ROUTINE_SCHEMA=DATABASE())
                     + (SELECT COUNT(*) FROM information_schema.EVENTS WHERE EVENT_SCHEMA=DATABASE())
                """;
            if (Convert.ToInt64(await command.ExecuteScalarAsync(token)) != 0)
                throw new InvalidOperationException("目标数据库非空且缺少迁移记录。");

            // 并发首次安装只有一个创建者可以初始化。空记账表本身不足以证明初始化成功。
            command.CommandText = """
                CREATE TABLE SchemaVersions (
                    ScriptNumber INT PRIMARY KEY,
                    ScriptName VARCHAR(256) CHARACTER SET ascii COLLATE ascii_bin NOT NULL UNIQUE,
                    ScriptHash CHAR(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
                    CompletedSteps INT NOT NULL,
                    DefinitionHashes LONGTEXT NOT NULL,
                    ExecutorId CHAR(32) NULL,
                    EngineVersion VARCHAR(256) NOT NULL,
                    UpdatedAtUtc DATETIME(6) NOT NULL
                )
                """;
            await command.ExecuteNonQueryAsync(token);
            await StartScriptAsync(command, 0, scripts[0], token);
        }

        // 先验证完整历史，拒绝裁剪、错序、摘要漂移和未确认的在途语句。
        command.CommandText = "SELECT ScriptNumber, ScriptName, ScriptHash, CompletedSteps, ExecutorId, DefinitionHashes FROM SchemaVersions ORDER BY ScriptNumber";
        var progress = new List<int>();
        var definitions = new Dictionary<string, string>(StringComparer.Ordinal);
        await using (var reader = await command.ExecuteReaderAsync(token))
        {
            while (await reader.ReadAsync(token))
            {
                var index = progress.Count;
                if (index >= scripts.Count || reader.GetInt32(0) != index ||
                    reader.GetString(1) != scripts[index].Name || reader.GetString(2) != scripts[index].Hash ||
                    index > 0 && progress[index - 1] != scripts[index - 1].Steps.Length)
                    throw new InvalidOperationException("迁移历史、预设或脚本摘要不匹配。");
                var step = reader.GetInt32(3);
                if (!reader.IsDBNull(4) || step < 0 || step > scripts[index].Steps.Length)
                    throw new InvalidOperationException($"迁移脚本 {index} 步骤 {step + 1} 的执行状态待核实，禁止自动重放。");
                var hashes = reader.GetString(5);
                var offset = 0;
                foreach (var statement in scripts[index].Steps.Take(step))
                {
                    if (ObjectName(statement) is not { } table) continue;
                    if (offset + 64 > hashes.Length) throw new InvalidOperationException("迁移表定义摘要缺失。");
                    definitions[table] = hashes.Substring(offset, 64);
                    offset += 64;
                }
                if (offset != hashes.Length) throw new InvalidOperationException("迁移表定义摘要与进度不一致。");
                progress.Add(step);
            }
        }
        if (progress.Count == 0)
            throw new InvalidOperationException("迁移记账表缺少基线记录。");

        await VerifyDefinitionsAsync(command, definitions, token);
        var count = 0;
        for (var i = 0; i < scripts.Count; i++)
        {
            if (i == progress.Count)
            {
                await StartScriptAsync(command, i, scripts[i], token);
                progress.Add(0);
            }
            if (progress[i] == scripts[i].Steps.Length) continue;
            await ExecuteStepsAsync(command, i, scripts[i], progress[i], definitions, token);
            progress[i] = scripts[i].Steps.Length;
            await VerifyDefinitionsAsync(command, definitions, token);
            count++;
        }
        command.Parameters.Clear();
        command.CommandText = "SELECT SchemaMode FROM fn_uuid_contract_state WHERE Id=1";
        if (await command.ExecuteScalarAsync(token) is not "Binary16")
            throw new InvalidOperationException("数据库 UUID 契约不匹配。");
        return new(true, count);
    }

    private static async Task<List<Script>> LoadAsync(DatabaseProvider provider, HashSet<string>? selected, CancellationToken token)
    {
        var plan = DistributedScript.Read(provider, selected);
        var scripts = new List<Script>();
        foreach (var entry in plan)
        {
            var name = entry.Name;
            var baseline = scripts.Count == 0;
            var resource = baseline ? $"Full.NET.Migrations.DbUp.Baselines.{provider}.sql" : name;
            using var reader = new StreamReader(typeof(DistributedBaseline).Assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException("缺少分布式数据库迁移资源。"));
            var sql = (await reader.ReadToEndAsync(token)).ReplaceLineEndings("\n");
            if (baseline && selected != null) sql = ProviderBaselineScope.Select(sql, selected);
            // 仅支持固定首行说明、行末分号分隔的内置脚本，不接受动态分隔符。
            if (!sql.StartsWith("-- ", StringComparison.Ordinal) || !sql.EndsWith(";\n", StringComparison.Ordinal))
                throw new InvalidOperationException("迁移资源格式无效。");
            var steps = sql[(sql.IndexOf('\n') + 1)..].Split(";\n", StringSplitOptions.RemoveEmptyEntries);
            if (steps.Length == 0) throw new InvalidOperationException("空迁移资源。");
            foreach (var step in steps) _ = ObjectName(step);
            var hash = DistributedScript.Digest(string.Concat(steps.Select(DistributedScript.Digest)));
            if (entry.Hash != hash || entry.StepCount != steps.Length)
                throw new InvalidOperationException("迁移 SQL 与发布步骤清单不一致。");
            scripts.Add(new(name, hash, steps));
        }
        return scripts;
    }

    // 只从已校验摘要的内置语句提取标识符，不能使用记账表提供的文本拼接 SQL。
    private const string ProducerProcedure = "fn_messaging_lock_producer";
    private static readonly string[] LockProcedures =
        [ProducerProcedure, "fn_notifications_lock_quota_policy", "fn_notifications_lock_send_intent",
            "fn_notifications_lock_wechat_binding"];

    private static string? ObjectName(string statement)
    {
        // 分隔符后可以有空行。仅在识别结构时忽略前导空白，步骤摘要与执行仍使用原文。
        statement = statement.TrimStart();
        foreach (var procedure in LockProcedures)
        {
            if (statement.StartsWith($"CREATE PROCEDURE {procedure}(", StringComparison.Ordinal)) return procedure;
        }
        // 增量允许裸表名或成对反引号，始终只提取符合命名规则的标识符。
        var match = Regex.Match(statement, @"^(?:CREATE|ALTER) TABLE (`?)(fn_[a-z0-9_]+)\1 ");
        if (match.Success) return match.Groups[2].Value;
        // 独立索引改变所属表的 SHOW CREATE TABLE，必须用建索引后的定义覆盖旧摘要。
        var index = Regex.Match(statement, @"^CREATE INDEX (?:IF NOT EXISTS )?IX_fn_[A-Za-z0-9_]+ ON (`?)(fn_[a-z0-9_]+)\1 \(");
        if (index.Success) return index.Groups[2].Value;
        // 412 的历史活动日回填只改变数据。保留原文参与步骤摘要，匹配时允许行首说明。
        if (Regex.IsMatch(statement, @"^(?:-- [^\n]*\n)*UPDATE fn_points_grant_request\nSET ActivityDate = "))
            return null;
        if (statement.StartsWith("INSERT INTO ", StringComparison.Ordinal)
            || statement.StartsWith("CREATE TRIGGER ", StringComparison.Ordinal)) return null;
        throw new InvalidOperationException("迁移步骤缺少已登记的结构校验策略。");
    }

    private static async Task<string> ReadDefinitionAsync(MySqlCommand command, string name, CancellationToken token)
    {
        var procedure = LockProcedures.Contains(name, StringComparer.Ordinal);
        command.CommandText = procedure ? $"SHOW CREATE PROCEDURE {name}" : $"SHOW CREATE TABLE `{name}`";
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) throw new InvalidOperationException("无法读取已迁移对象定义。");
        return DistributedScript.Digest(reader.GetString(procedure ? 2 : 1).ReplaceLineEndings("\n"));
    }

    // 同表可以有多次后置外键变更，仅与最后一次成功记账的定义比较。
    private static async Task VerifyDefinitionsAsync(MySqlCommand command, Dictionary<string, string> definitions, CancellationToken token)
    {
        var expected = new HashSet<string>(definitions.Keys, StringComparer.OrdinalIgnoreCase) { "SchemaVersions" };
        expected.ExceptWith(LockProcedures);
        command.CommandText = "SELECT TABLE_NAME, TABLE_TYPE FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE()";
        await using (var reader = await command.ExecuteReaderAsync(token))
        {
            while (await reader.ReadAsync(token))
                if (reader.GetString(1) != "BASE TABLE" || !expected.Remove(reader.GetString(0)))
                    throw new InvalidOperationException("目标数据库包含未登记的对象。");
        }
        if (expected.Count != 0)
            throw new InvalidOperationException("已记账的数据库表缺失。");
        foreach (var (name, hash) in definitions)
            if (await ReadDefinitionAsync(command, name, token) != hash)
                throw new InvalidOperationException(name == ProducerProcedure
                    ? "已记账的事件流锁定过程定义发生变化。"
                    : LockProcedures.Contains(name, StringComparer.Ordinal)
                        ? $"已记账的通知锁定过程定义发生变化：{name}。"
                        : $"已记账的表定义发生变化：{name}。");
    }

    private static async Task StartScriptAsync(MySqlCommand command, int number, Script script, CancellationToken token)
    {
        command.Parameters.Clear();
        command.CommandText = """
            INSERT INTO SchemaVersions (ScriptNumber, ScriptName, ScriptHash, CompletedSteps, DefinitionHashes, EngineVersion, UpdatedAtUtc)
            VALUES (@Number, @Name, @Hash, 0, '', VERSION(), UTC_TIMESTAMP(6))
            """;
        command.Parameters.AddWithValue("@Number", number);
        command.Parameters.AddWithValue("@Name", script.Name);
        command.Parameters.AddWithValue("@Hash", script.Hash);
        await command.ExecuteNonQueryAsync(token);
    }

    private static async Task ExecuteStepsAsync(MySqlCommand command, int number, Script script, int start,
        Dictionary<string, string> definitions, CancellationToken token)
    {
        command.Parameters.Clear();
        command.Parameters.AddWithValue("@Number", number);
        command.Parameters.AddWithValue("@Hash", script.Hash);
        command.Parameters.AddWithValue("@Owner", Guid.CreateVersion7().ToString("N"));
        var step = command.Parameters.Add("@Step", MySqlDbType.Int32);
        var definition = command.Parameters.Add("@Definition", MySqlDbType.VarChar);
        for (var i = start; i < script.Steps.Length; i++)
        {
            step.Value = i;
            command.CommandText = """
                UPDATE SchemaVersions SET ExecutorId=@Owner, UpdatedAtUtc=UTC_TIMESTAMP(6)
                WHERE ScriptNumber=@Number AND ScriptHash=@Hash AND CompletedSteps=@Step AND ExecutorId IS NULL
                """;
            if (await command.ExecuteNonQueryAsync(token) != 1)
                throw new InvalidOperationException("迁移步骤已由其他执行者取得。");

            // DDL 可能隐式提交。断线或取消时保留持有者，避免另一会话重交仍在运行的任务。
            command.CommandText = script.Steps[i];
            await command.ExecuteNonQueryAsync(token);
            definition.Value = ObjectName(script.Steps[i]) is { } table
                ? definitions[table] = await ReadDefinitionAsync(command, table, token)
                : string.Empty;
            command.CommandText = """
                UPDATE SchemaVersions SET ExecutorId=NULL, CompletedSteps=CompletedSteps+1,
                    DefinitionHashes=CONCAT(DefinitionHashes,@Definition), UpdatedAtUtc=UTC_TIMESTAMP(6)
                WHERE ScriptNumber=@Number AND ScriptHash=@Hash AND CompletedSteps=@Step AND ExecutorId=@Owner
                """;
            if (await command.ExecuteNonQueryAsync(token) != 1)
                throw new InvalidOperationException("迁移执行权丢失，已停止后续步骤。");
        }
    }
}
