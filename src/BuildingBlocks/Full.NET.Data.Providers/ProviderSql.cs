using System.Data;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
#if FULLNET_ORACLE
using Oracle.ManagedDataAccess.Client;
#endif

namespace Full.NET.Data.Providers;

/// <summary>处理框架固定语句的分页、参数与锁。传入的 SQL 已完成作用域校验，绝不把参数值写入文本。</summary>
internal static class ProviderSql
{
    private const RegexOptions Flags = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex Literal = new(@"'(?:''|[^'])*'|--[^\r\n]*|/\*[\s\S]*?\*/", Flags);
    private static readonly Regex Page = new(@"\bLIMIT\s+(@\w+|\d+)(?:\s+OFFSET\s+(@\w+|\d+))?", Flags);
    private static readonly ConditionalWeakTable<string, OracleBindingPlan> OraclePlans = new();

    // Oracle 方言和参数名只取决于 SQL 文本。弱键随调用方文本释放，计划不保存参数值或连接状态。
    internal static OracleBindingPlan GetOraclePlan(string text) => OraclePlans.GetValue(text, static source =>
    {
        var sql = Render(source, oracle: true, nullNames: null);
        var names = Regex.Matches(sql, @":p_(\w+)")
            .Select(match => match.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new(sql, names);
    });

    internal sealed record OracleBindingPlan(string Sql, IReadOnlySet<string> ParameterNames);

    /// <summary>将框架支持的固定 SQL 语句转换为目标提供程序的方言。</summary>
    /// <param name="text">已在执行边界完成作用域校验的 SQL；不能接收任意外部 SQL。</param>
    /// <param name="oracle">为 <see langword="true"/> 时使用 Oracle 方言；否则使用 PostgreSQL 方言。</param>
    /// <param name="nullNames">当前命令中值已确认为空的参数名；仅用于 PostgreSQL 的空值谓词转换。</param>
    internal static string Render(string text, bool oracle, IReadOnlySet<string>? nullNames)
    {
        var sql = text.Trim().TrimEnd(';');
        if (sql.StartsWith("SELECT GET_LOCK(", StringComparison.OrdinalIgnoreCase)
            || sql.StartsWith("SELECT RELEASE_LOCK(", StringComparison.OrdinalIgnoreCase)
            || sql.StartsWith("SELECT CASE WHEN IS_USED_LOCK(", StringComparison.OrdinalIgnoreCase))
            return SessionLock(sql, oracle);

        // 先隔离字面量和注释，避免方言替换或按分号拆分语句时改写其中的内容。
        var literals = new List<string>();
        sql = Literal.Replace(sql, match =>
        {
            literals.Add(match.Value);
            return $"\u001f{literals.Count - 1}\u001f";
        });
        // PostgreSQL 不能从首个 IS NULL 判断推断未知参数类型。仅替换已确认为空的检查，
        // 保留与真实列比较的命名参数，由服务器根据列类型推断。字符串和注释已隔离。
        if (!oracle && nullNames is { Count: > 0 })
            sql = Regex.Replace(sql, @"@(\w+)(?=\s+IS\s+(?:NOT\s+)?NULL\b)",
                match => nullNames.Contains(match.Groups[1].Value) ? "NULL" : match.Value, Flags);
        sql = Regex.Replace(sql, @"\x60(\w+)\x60", "$1", Flags);
        sql = Regex.Replace(sql, @"TIMESTAMPADD\(MICROSECOND,\s*RemainingMilliseconds\s*\*\s*1000,\s*@Now\)",
            oracle ? "(@Now + NUMTODSINTERVAL(RemainingMilliseconds / 1000, 'SECOND'))"
                : "(@Now + RemainingMilliseconds * INTERVAL '1 millisecond')", Flags);
        sql = Regex.Replace(sql, @"TIMESTAMPDIFF\(MICROSECOND,\s*@Now,\s*DueAtUtc\)\s+DIV\s+1000",
            oracle ? "TRUNC((EXTRACT(DAY FROM (DueAtUtc-@Now))*86400 + EXTRACT(HOUR FROM (DueAtUtc-@Now))*3600 + EXTRACT(MINUTE FROM (DueAtUtc-@Now))*60 + EXTRACT(SECOND FROM (DueAtUtc-@Now)))*1000)"
                : "TRUNC(EXTRACT(EPOCH FROM (DueAtUtc-@Now))*1000)", Flags);
        // Oracle 的 UTC 列是无时区 TIMESTAMP。使用有时区的 CURRENT_TIMESTAMP 会按会话时区解释列值。
        sql = Regex.Replace(sql, @"\bUTC_TIMESTAMP\(\d*\)", oracle ? "SYS_EXTRACT_UTC(SYSTIMESTAMP)" : "CURRENT_TIMESTAMP", Flags);
        sql = Regex.Replace(sql, @"\bUNHEX\((\x1f\d+\x1f)\)", oracle ? "HEXTORAW($1)" : "CAST($1 AS uuid)", Flags);
        sql = Regex.Replace(sql, @"\bX(\x1f\d+\x1f)", oracle ? "HEXTORAW($1)" : "CAST($1 AS uuid)", Flags);
        sql = ProviderExpressions.Render(sql, oracle);
        sql = Regex.Replace(sql, @"\bUNHEX\(REPLACE\(([\w.@]+),\s*\u001f\d+\u001f,\s*\u001f\d+\u001f\)\)",
            oracle ? "HEXTORAW(REPLACE($1,'-',''))" : "CAST($1 AS uuid)", Flags);
        sql = Regex.Replace(sql, @"\bON\s+DUPLICATE\s+KEY\s+UPDATE\s+(\w+)\s*=\s*(?:fn_\w+\.)?\1\s*$",
            oracle ? "/*ignore_duplicate*/" : "ON CONFLICT DO NOTHING", Flags);
        if (sql.Contains("ON DUPLICATE KEY", StringComparison.OrdinalIgnoreCase)
            && sql.StartsWith("INSERT INTO fn_messaging_inbox_message", StringComparison.OrdinalIgnoreCase))
            sql = Inbox(sql, oracle);
        else if (sql.Contains("ON DUPLICATE KEY", StringComparison.OrdinalIgnoreCase))
            sql = ProviderUpsert.Render(sql, oracle);

        sql = string.Join(";", sql.Split(';').Select(part => RenderStatement(part.Trim(), oracle)));
        return Regex.Replace(sql, @"\u001f(\d+)\u001f", m =>
            literals[int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)]);
    }

    private static string RenderStatement(string sql, bool oracle)
    {
        sql = ProviderStatements.Render(sql, oracle);
        var limit = Page.Match(sql);
        if (limit.Success && (sql.StartsWith("DELETE ", StringComparison.OrdinalIgnoreCase)
            || sql.StartsWith("UPDATE ", StringComparison.OrdinalIgnoreCase))
            && limit.Index + limit.Length == sql.Length)
        {
            var target = Regex.Match(sql, @"^(?:DELETE\s+FROM|UPDATE)\s+(\w+)\s+", Flags);
            var where = Regex.Match(sql, @"\sWHERE\s", Flags);
            if (!target.Success || !where.Success)
                throw new NotSupportedException("无法确定批量写入的目标或过滤条件。");
            var key = oracle ? "ROWID" : "ctid";
            var take = oracle ? $"FETCH FIRST {limit.Groups[1]} ROWS ONLY" : limit.Value;
            var end = Regex.Match(sql, @"\sORDER\s+BY\s", Flags);
            var predicate = sql[(where.Index + where.Length)..(end.Success ? end.Index : limit.Index)];
            sql = $"{sql[..where.Index]} WHERE ({predicate}) AND {key} IN (SELECT {key} FROM {target.Groups[1]} {sql[where.Index..limit.Index]} {take} FOR UPDATE SKIP LOCKED)";
            if (oracle) sql = sql.Replace(" ROWS ONLY FOR UPDATE SKIP LOCKED)", " ROWS ONLY)", StringComparison.Ordinal);
        }

        if (!oracle)
        {
            sql = Regex.Replace(sql, @"\bJSON_TABLE\(\s*(@\w+)\s*,", "JSON_TABLE(CAST($1 AS jsonb),", Flags);
            sql = Regex.Replace(sql, @"\bINSTR\(", "strpos(", Flags);
            sql = Regex.Replace(sql, @"\bAS\s+(?:SIGNED|UNSIGNED)\b", "AS bigint", Flags);
            return sql;
        }

        sql = Regex.Replace(sql, @"\b(FROM|JOIN|UPDATE|INTO)\s+(\w+)\s+AS\s+(\w+)", "$1 $2 $3", Flags);
        sql = Regex.Replace(sql, @"\bAS\s+(?:SIGNED|UNSIGNED)\b", "AS NUMBER(19)", Flags);
        if (sql.Contains("JSON_TABLE(", StringComparison.OrdinalIgnoreCase))
        {
            sql = Regex.Replace(sql, @"\bBIGINT\s+PATH\b", "NUMBER(19) PATH", Flags);
            sql = Regex.Replace(sql, @"\bTEXT\s+PATH\b", "CLOB PATH", Flags);
            sql = sql.Replace("SELECT requested.Ordinal,", "SELECT CAST(requested.Ordinal AS NUMBER(9)) AS Ordinal,", StringComparison.OrdinalIgnoreCase);
            sql = Regex.Replace(sql, @"\)\s*\)\s+AS\s+(\w+)", ")) $1", Flags);
            sql = Regex.Replace(sql, @"\b(?:INT|INTEGER)\s+PATH\b", "NUMBER(10) PATH", Flags);
            sql = Regex.Replace(sql, @"\b(?:VAR)?CHAR\((\d+)\)\s+PATH\b", "VARCHAR2($1) PATH", Flags);
        }
        // Oracle 不允许 FETCH FIRST 和 FOR UPDATE 同层出现，先按原谓词排序取候选行。
        var locking = Regex.Match(sql, @"\s+LIMIT\s+(@\w+|\d+)\s+FOR UPDATE(\s+SKIP LOCKED)?$", Flags);
        if (locking.Success)
        {
            sql = ProviderStatements.LockPage(sql, locking);
        }
        sql = Page.Replace(sql, m => (m.Groups[2].Success ? $"OFFSET {m.Groups[2]} ROWS " : "")
            + $"FETCH FIRST {m.Groups[1]} ROWS ONLY");
        sql = Regex.Replace(sql, @"(?<!@)\b(Audit|Mode|Level|Access|Resource|Comment|Size|Session|Initial|Cluster|Exclusive|Share|Successful|Validate|Offline|Online|Prior|Synonym|Trigger|View|Rename|Modify|Grant|Revoke|Start|Immediate|Long|Increment|Option)\b",
            m => "\"" + m.Value.ToUpperInvariant() + "\"", Flags);
        return Regex.Replace(sql, @"@(\w+)", ":p_$1", Flags);
    }

    private static string Inbox(string sql, bool oracle)
    {
        var insert = sql[..sql.IndexOf("ON DUPLICATE KEY", StringComparison.OrdinalIgnoreCase)];
        var read = sql[sql.IndexOf(';')..];
        const string update = " SET Attempts=Attempts+1, Status=@StatusProcessing WHERE Status=@StatusFailed AND PayloadHash=@PayloadHash";
        if (oracle)
        {
            // 在同一 PL/SQL 块锁定并取值。自动提交会关闭 FOR UPDATE 游标，禁止跨往返继续读取它。
            return $"""
                DECLARE v_status VARCHAR2(16); v_hash RAW(32);
                BEGIN
                    BEGIN
                        {insert};
                    EXCEPTION WHEN DUP_VAL_ON_INDEX THEN
                        UPDATE fn_messaging_inbox_message {update}
                        AND ConsumerName=@ConsumerName AND MessageId=@MessageId;
                    END;
                    SELECT Status, PayloadHash INTO v_status, v_hash FROM fn_messaging_inbox_message
                    WHERE ConsumerName=@ConsumerName AND MessageId=@MessageId FOR UPDATE;
                    OPEN :fn_result FOR SELECT v_status AS Status, v_hash AS PayloadHash FROM dual;
                END;
                """;
        }
        return insert + "ON CONFLICT (ConsumerName, MessageId) DO UPDATE" + update.Replace("Attempts+1", "fn_messaging_inbox_message.Attempts+1").Replace("WHERE Status", "WHERE fn_messaging_inbox_message.Status").Replace("AND PayloadHash", "AND fn_messaging_inbox_message.PayloadHash") + read;
    }

    private static string SessionLock(string sql, bool oracle)
    {
        bool release = sql.Contains("RELEASE_LOCK", StringComparison.OrdinalIgnoreCase);
        bool check = sql.Contains("IS_USED_LOCK", StringComparison.OrdinalIgnoreCase);
        if (!oracle)
        {
            const string key = "hashtextextended(@Resource, 0)";
            if (check)
                return $"SELECT COUNT(*) FROM pg_locks WHERE locktype='advisory' AND pid=pg_backend_pid() AND granted AND objsubid=1 AND classid=(({key} >> 32) & 4294967295)::oid AND objid=({key} & 4294967295)::oid";
            return $"SELECT {(release ? "pg_advisory_unlock" : "pg_try_advisory_lock")}({key})::int";
        }
        const string id = "DBMS_UTILITY.GET_HASH_VALUE(:p_Resource, 0, 1073741823)";
        if (release) return $"DECLARE n NUMBER; BEGIN n := DBMS_LOCK.RELEASE({id}); END;";
        var timeout = sql.Contains("@TimeoutSeconds", StringComparison.Ordinal) ? ":p_TimeoutSeconds" : "0";
        var result = check
            ? $"IF n=0 THEN n := DBMS_LOCK.RELEASE({id}); END IF; OPEN :fn_result FOR SELECT CASE WHEN n=4 THEN 1 ELSE 0 END FROM dual;"
            : "OPEN :fn_result FOR SELECT CASE WHEN n=0 THEN 1 ELSE 0 END FROM dual;";
        return $"DECLARE n NUMBER; BEGIN n := DBMS_LOCK.REQUEST({id},6,{timeout},FALSE); {result} END;";
    }

#if FULLNET_ORACLE
    internal static void BindOracleBatch(OracleCommand command)
    {
        foreach (OracleParameter p in command.Parameters) p.ParameterName = "p_" + p.ParameterName;
        var sql = command.CommandText;
        if (sql.Contains(":fn_count", StringComparison.Ordinal))
            command.Parameters.Add("fn_count", OracleDbType.Int32, ParameterDirection.Output);
        if (sql.StartsWith("DECLARE ", StringComparison.Ordinal))
        {
            if (sql.Contains(":fn_result", StringComparison.Ordinal))
                command.Parameters.Add("fn_result", OracleDbType.RefCursor, ParameterDirection.Output);
            return;
        }
        if (sql.StartsWith("BEGIN ", StringComparison.Ordinal)) return;
        if (!sql.Contains(';') && !sql.Contains("/*ignore_duplicate*/", StringComparison.Ordinal)) return;
        const string affectedMarker = "/* fullnet_count_affected */";
        var countAffected = sql.StartsWith(affectedMarker, StringComparison.Ordinal);
        if (countAffected)
        {
            sql = sql[affectedMarker.Length..].TrimStart();
            command.Parameters.Add("fn_count", OracleDbType.Int32, ParameterDirection.Output);
        }
        // Oracle 的匿名块返回 -1。显式要求影响行数的纯 DML 批次使用同一事务内各语句的 SQL%ROWCOUNT。
        var batch = new System.Text.StringBuilder(countAffected ? "DECLARE n PLS_INTEGER := 0; BEGIN " : "BEGIN ");
        var index = 0;
        foreach (var part in Regex.Split(sql, @";(?=(?:[^']*'[^']*')*[^']*$)").Select(x => x.Trim()).Where(x => x.Length > 0))
        {
            if (countAffected)
            {
                if (!Regex.IsMatch(part, @"^(INSERT|UPDATE|DELETE|MERGE)\s", Flags)
                    || part.EndsWith("/*ignore_duplicate*/", StringComparison.Ordinal))
                    throw new InvalidOperationException("影响行数批次只接受普通 DML。");
                batch.Append(part).Append("; n := n + SQL%ROWCOUNT; ");
                continue;
            }
            if (part.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || part.StartsWith("WITH ", StringComparison.OrdinalIgnoreCase))
            {
                var name = $"fn_result{index++}";
                command.Parameters.Add(name, OracleDbType.RefCursor, ParameterDirection.Output);
                batch.Append($"OPEN :{name} FOR {part}; ");
            }
            else if (part.EndsWith("/*ignore_duplicate*/", StringComparison.Ordinal))
                batch.Append($"BEGIN {part}; EXCEPTION WHEN DUP_VAL_ON_INDEX THEN NULL; END; ");
            else batch.Append(part).Append("; ");
        }
        if (countAffected) batch.Append(":fn_count := n; ");
        command.CommandText = batch.Append("END;").ToString();
    }
#endif
}
