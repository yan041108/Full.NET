using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;

namespace Full.NET.Migrations.DbUp;

/// <summary>仅由 Migrator 初始化专用 schema 并执行有序增量。已发布的基线不可原地修改。</summary>
internal static class ProviderBaseline
{
    /// <summary>按就绪检查使用的记账清单依次应用 PostgreSQL 或 Oracle 基线、增量与修复。</summary>
    /// <param name="options">目标提供程序与迁移连接配置。</param>
    /// <param name="manifest">冻结应用范围；未指定范围时应用完整清单。</param>
    /// <param name="token">用于取消资源读取和异步数据库调用的令牌。</param>
    /// <returns>成功执行的脚本数；摘要一致而跳过的脚本不计入。</returns>
    /// <remarks>Oracle 通过进度与脚本摘要约束恢复；取消或失败后不得替换原脚本再尝试续跑。</remarks>
    internal static async Task<MigrationResult> ApplyAsync(DatabaseOptions options,
        FrameworkManifestMigrationOptions manifest, CancellationToken token)
    {
        var selected = FrameworkManifestMigrationScope.TryLoadAllowedScriptNames(manifest);
        var scripts = DatabaseSchemaRequirements.ProviderScripts(options.Provider, selected);
        var count = 0;
        foreach (var script in scripts)
        {
            var baseline = script == scripts[0];
            var resource = baseline ? $"Full.NET.Migrations.DbUp.Baselines.{options.Provider}.sql" : script;
            count += (await ApplyScriptAsync(options, script, resource, baseline, selected, token)).ExecutedScriptCount;
        }
        return new(true, count);
    }

    private static async Task<MigrationResult> ApplyScriptAsync(DatabaseOptions options, string script,
        string resource, bool baseline, HashSet<string>? selected, CancellationToken token)
    {
        await using var stream = typeof(ProviderBaseline).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("缺少数据库初始结构。");
        using var reader = new StreamReader(stream);
        var sql = (await reader.ReadToEndAsync(token)).ReplaceLineEndings("\n");
        if (selected is not null && (baseline || script.StartsWith("Full.NET.Migrations.DbUp.BaselineRepairs.", StringComparison.Ordinal)))
            sql = ProviderBaselineScope.Select(sql, selected);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
        var oracle = options.Provider == DatabaseProvider.Oracle;
        await using var connection = RelationalProvider.Create(options.Provider, options.ConnectionString, true);
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandTimeout = options.CommandTimeoutSeconds;

        async Task Execute(string text)
        {
            command.CommandText = text;
            await command.ExecuteNonQueryAsync(token);
        }

        async Task<object?> Scalar(string text)
        {
            command.CommandText = text;
            return await command.ExecuteScalarAsync(token);
        }

        // PostgreSQL 的 DDL 和记账在同一个事务中，事务锁也覆盖空库首次并发启动。
        await using var transaction = oracle ? null : await connection.BeginTransactionAsync(token);
        command.Transaction = transaction;
        if (!oracle) await Execute("SELECT pg_advisory_xact_lock(731521842)");
        // 只有本次初始化写入的进度记录允许恢复。首次运行拒绝接管已有业务对象。
        if (oracle && await Scalar("SELECT 1 FROM user_tables WHERE table_name='FN_PLATFORM_MIGRATION_STEP'") is null
            && await Scalar("SELECT 1 FROM user_tables WHERE table_name LIKE 'FN\\_%' ESCAPE '\\' AND ROWNUM=1") is not null)
            throw new InvalidOperationException("Oracle 基线必须使用独立的空用户。");
        if (!oracle && baseline && await Scalar("SELECT 1 FROM pg_tables WHERE schemaname=current_schema() AND tablename='schemaversions'") is null
            && await Scalar("SELECT 1 FROM pg_tables WHERE schemaname=current_schema() AND left(tablename,3)='fn_' LIMIT 1") is not null)
            throw new InvalidOperationException("PostgreSQL 基线需要空的应用 schema。");
        if (oracle) await Execute("ALTER SESSION SET TIME_ZONE = '+00:00'");
        await Execute("CREATE TABLE IF NOT EXISTS SchemaVersions (ScriptName VARCHAR(256) PRIMARY KEY, ScriptHash VARCHAR(64) NOT NULL)");
        if (baseline && await Scalar($"SELECT COUNT(*) FROM SchemaVersions WHERE ScriptName LIKE 'Full.NET.Migrations.DbUp.Baselines.%' AND ScriptName <> '{script}'") is { } other
            && Convert.ToInt32(other, System.Globalization.CultureInfo.InvariantCulture) != 0)
            throw new InvalidOperationException("数据库已绑定其他预设的基线。");
        // 名称仅来自内置清单，摘要仅含十六进制，禁止将连接配置或外部参数拼入脚本。
        var applied = await Scalar($"SELECT ScriptHash FROM SchemaVersions WHERE ScriptName = '{script}'");
        if (applied is not null)
        {
            if (!string.Equals(applied.ToString(), hash, StringComparison.Ordinal))
                throw new InvalidOperationException("已执行的数据库基线摘要不一致。");
            return new(true, 0);
        }

        if (oracle)
        {
            // Oracle DDL 隐式提交。独立连接持有记账表锁，避免两个部署者交错创建对象或重复初始化。
            await Execute("CREATE TABLE IF NOT EXISTS fn_platform_migration_step (Id NUMBER(1) PRIMARY KEY, ScriptHash VARCHAR2(64) NOT NULL, StepNumber NUMBER NOT NULL)");
            await Execute("COMMIT");
            await using var mutex = RelationalProvider.Create(options.Provider, options.ConnectionString, true);
            await mutex.OpenAsync(token);
            await using var lease = await mutex.BeginTransactionAsync(token);
            await using var guard = mutex.CreateCommand();
            guard.Transaction = lease;
            guard.CommandText = "LOCK TABLE SchemaVersions IN EXCLUSIVE MODE NOWAIT";
            await guard.ExecuteNonQueryAsync(token);
            guard.CommandText = $"SELECT ScriptHash FROM SchemaVersions WHERE ScriptName='{script}'";
            if (await guard.ExecuteScalarAsync(token) is string previous)
            {
                if (previous != hash) throw new InvalidOperationException("迁移校验失败。");
                return new(true, 0);
            }
            // 上一个脚本已记账才可复用断点。失败后不可用另一份同名脚本覆盖进度。
            await Execute("DELETE FROM fn_platform_migration_step WHERE ScriptHash IN (SELECT ScriptHash FROM SchemaVersions)");
            await Execute($"MERGE INTO fn_platform_migration_step t USING (SELECT 1 Id FROM dual) s ON (t.Id=s.Id) WHEN NOT MATCHED THEN INSERT (Id, ScriptHash, StepNumber) VALUES (1, '{hash}', 0)");
            await Execute("COMMIT");
            var progress = await Scalar($"SELECT StepNumber FROM fn_platform_migration_step WHERE Id=1 AND ScriptHash='{hash}'")
                ?? throw new InvalidOperationException("未完成的迁移与当前基线不一致。");
            var statements = sql[(sql.IndexOf('\n') + 1)..].Split(";\n", StringSplitOptions.RemoveEmptyEntries);
            var start = Convert.ToInt32(progress, System.Globalization.CultureInfo.InvariantCulture);
            if (start < 0 || start > statements.Length)
                throw new InvalidOperationException("Oracle 基线进度超出当前脚本范围。");
            for (var i = start; i < statements.Length; i++)
            {
                var statement = statements[i];
                // 只允许重放当前断点。Oracle 23 的 IF NOT EXISTS 处理 DDL 成功但尚未记账的窗口。
                if (i == start && statement.StartsWith("CREATE ", StringComparison.Ordinal)
                    && !statement.Contains("IF NOT EXISTS", StringComparison.Ordinal))
                    statement = statement.Replace("CREATE TABLE ", "CREATE TABLE IF NOT EXISTS ", StringComparison.Ordinal)
                        .Replace("INDEX ", "INDEX IF NOT EXISTS ", StringComparison.Ordinal);
                if (statement.StartsWith("ALTER TABLE ", StringComparison.Ordinal) && i == start)
                {
                    var parts = statement.Split(' ');
                    // Oracle 增列与写进度分两次提交。只认可断点处同名、同类型且允许为空的列。
                    var found = parts switch
                    {
                        ["ALTER", "TABLE", _, "ADD", _, "NUMBER(10)", "NULL"] =>
                            await Scalar($"SELECT 1 FROM user_tab_columns WHERE table_name=UPPER('{parts[2]}') AND column_name=UPPER('{parts[4]}') AND data_type='NUMBER' AND data_precision=10 AND data_scale=0 AND nullable='Y'"),
                        ["ALTER", "TABLE", _, "ADD", _, "VARCHAR2(2000)", "NULL"] =>
                            await Scalar($"SELECT 1 FROM user_tab_columns WHERE table_name=UPPER('{parts[2]}') AND column_name=UPPER('{parts[4]}') AND data_type='VARCHAR2' AND char_length=2000 AND nullable='Y'"),
                        ["ALTER", "TABLE", _, "ADD", _, "RAW(16)", "NULL"] =>
                            await Scalar($"SELECT 1 FROM user_tab_columns WHERE table_name=UPPER('{parts[2]}') AND column_name=UPPER('{parts[4]}') AND data_type='RAW' AND data_length=16 AND nullable='Y'"),
                        _ => await Scalar($"SELECT 1 FROM user_constraints WHERE table_name=UPPER('{parts[2]}') AND constraint_name=UPPER('{parts[5]}') AND status='ENABLED'")
                    };
                    if ((parts[3] == "ADD" && found is not null) || (parts[3] == "DROP" && found is null))
                    {
                        await Execute($"UPDATE fn_platform_migration_step SET StepNumber={i + 1} WHERE Id=1");
                        continue;
                    }
                }
                await Execute(statement);
                await Execute($"UPDATE fn_platform_migration_step SET StepNumber={i + 1} WHERE Id=1");
            }
            guard.CommandText = $"INSERT INTO SchemaVersions (ScriptName,ScriptHash) VALUES ('{script}','{hash}')";
            await Execute("COMMIT");
            await guard.ExecuteNonQueryAsync(token);
            await lease.CommitAsync(token);
        }
        else
        {
            await Execute(sql);
            await Execute($"INSERT INTO SchemaVersions (ScriptName,ScriptHash) VALUES ('{script}','{hash}')");
            await transaction!.CommitAsync(token);
        }

        return new(true, 1);
    }
}
