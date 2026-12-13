using System.Text.RegularExpressions;

namespace Full.NET.Data.Providers;

/// <summary>处理框架固定的关联写入、递归查询以及锁定目标。保留原语句所有租户、版本与授权谓词。</summary>
internal static class ProviderStatements
{
    private const RegexOptions Flags = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline;

    internal static string Render(string sql, bool oracle)
    {
        if (sql.StartsWith("UPDATE ", StringComparison.OrdinalIgnoreCase))
        {
            sql = Regex.Replace(sql, @"^UPDATE (\w+) (?:AS )?(\w+)\s+INNER JOIN (.*?)\s+ON (.*?)\s+SET (.*?)\s+WHERE (.*)$", m =>
            {
                var g = m.Groups;
                var assignments = oracle ? g[5].Value : Regex.Replace(g[5].Value, $@"(^|,\s*){g[2]}\.(\w+)(?=\s*=)", "$1$2", Flags);
                return $"UPDATE {g[1]} {g[2]} SET {assignments} FROM {g[3]} WHERE ({g[4]}) AND ({g[6]})";
            }, Flags);
        }

        sql = Regex.Replace(sql, @"^DELETE (\w+)\s+FROM (\w+) (?:AS )?\1\s+INNER JOIN (.*?)\s+ON (.*?)\s+WHERE (.*)$",
            "DELETE FROM $2 $1 WHERE EXISTS (SELECT 1 FROM $3 WHERE ($4) AND ($5))", Flags);
        if (sql.StartsWith("WITH RECURSIVE descendants", StringComparison.OrdinalIgnoreCase)
            && sql.Contains("DELETE target", StringComparison.OrdinalIgnoreCase))
        {
            var tree = sql[..sql.IndexOf("DELETE target", StringComparison.OrdinalIgnoreCase)];
            sql = $"""
                DELETE FROM fn_regions_administrative_region target
                WHERE target.Id <> @Id AND target.Id IN ({tree} SELECT Id FROM descendants)
                  AND NOT EXISTS (SELECT 1 FROM fn_regions_administrative_region child WHERE child.ParentId=target.Id)
                """;
        }
        sql = Regex.Replace(sql, @"\s+LIMIT @MaxNodes\)\s+(SELECT [^;]* FROM RegionTree)$", ") $1 LIMIT @MaxNodes", Flags);

        if (!oracle)
        {
            if (Regex.IsMatch(sql, @"FROM fn_ai_knowledge_index_task AS task INNER JOIN fn_ai_knowledge_document AS document.*LEFT JOIN fn_ai_knowledge_import", Flags))
                sql = Regex.Replace(sql, @"FOR UPDATE$", "FOR UPDATE OF task, document, knowledge, version", Flags);
            if (sql.Contains("FROM fn_identity_user_role AS userRole", StringComparison.OrdinalIgnoreCase))
                sql = Regex.Replace(sql, @"FOR UPDATE$", "FOR UPDATE OF userRole, roleObject, identityUser", Flags);
            if (Regex.IsMatch(sql, @"FROM fn_document_item AS i\s+LEFT JOIN", Flags))
                sql = Regex.Replace(sql, @"FOR UPDATE$", "FOR UPDATE OF i", Flags);
            if (sql.Contains("FROM fn_jobs_execution e", StringComparison.OrdinalIgnoreCase))
                sql = sql.Replace("FOR UPDATE SKIP LOCKED", "FOR UPDATE OF e SKIP LOCKED", StringComparison.OrdinalIgnoreCase);
            return sql;
        }

        sql = Regex.Replace(sql, @"\bWITH RECURSIVE (category_tree|RegionTree|descendants|ancestors|unit_tree) AS", m =>
            "WITH " + m.Groups[1].Value + (m.Groups[1].Value.ToLowerInvariant() switch
            {
                "regiontree" => " (Id, ParentId, Code, Name, Level, DisplayOrder, Depth) AS",
                "ancestors" => " (Id, ParentId, Depth) AS",
                "category_tree" => " (Id, Depth) AS",
                _ => " (Id) AS"
            }), Flags);
        // Oracle 禁止 INSERT SELECT FOR UPDATE。先按相同的租户、租约和版本条件锁定任务，
        // 再在同一语句块中复核原始 INSERT SELECT，返回实际影响行数供上层 CAS 判断。
        if (sql.StartsWith("INSERT INTO fn_ai_knowledge_", StringComparison.OrdinalIgnoreCase)
            && sql.EndsWith(" FOR SHARE", StringComparison.OrdinalIgnoreCase))
        {
            var insert = sql[..^10];
            var from = insert[insert.IndexOf(" FROM ", StringComparison.OrdinalIgnoreCase)..];
            const string key = "fn_ai_knowledge_index_task.Id";
            sql = $"DECLARE n NUMBER := 0; BEGIN FOR locked IN (SELECT {key} {from} FOR UPDATE OF {key}) LOOP "
                + $"{insert}; n := SQL%ROWCOUNT; EXIT; END LOOP; :fn_count := n; END;";
        }
        sql = Regex.Replace(sql, @"THEN ([\w.@]+SourceJson) ELSE (\x1f\d+\x1f) END",
            "THEN TO_CLOB($1) ELSE TO_CLOB($2) END", Flags);
        sql = Regex.Replace(sql, @"\)\s+AS members\s*\)", ") members)", Flags);
        sql = Regex.Replace(sql, @"\bFOR SHARE$", "FOR UPDATE", Flags);
        sql = Regex.Replace(sql, @"\b([\w.]+)\s*&\s*(@\w+)", "BITAND($1,$2)", Flags);
        sql = Regex.Replace(sql, @"\)\s+AS\s+(?!SIGNED|UNSIGNED|NUMBER|RAW)(\w+)(?=\s+(?:ON|WHERE|ORDER BY|INNER JOIN|LEFT JOIN|UNION)\b|$|\s*\)(?!\s+AS\b))", ") $1", Flags);
        sql = Regex.Replace(sql, @"\bAS Number\s+FROM\b", "AS \"NUMBER\" FROM", Flags);
        sql = Regex.Replace(sql, @"COALESCE\(directory.TagsJson,(\x1f\d+\x1f)\)", "COALESCE(directory.TagsJson,TO_CLOB($1))", Flags);
        sql = Regex.Replace(sql, @"(\w+\.ApiKeyProtected)\s*=\s*(@\w+)", "DBMS_LOB.COMPARE($1,TO_CLOB($2))=0", Flags);
        sql = Regex.Replace(sql, @"(\w+\.(?:ProviderKey|ModelId|EndpointBaseUrl|OrganizationId))=(\w+\.Approved\w+)", "DBMS_LOB.COMPARE(TO_CLOB($1),$2)=0", Flags);
        sql = Regex.Replace(sql, @"(\w+\.ApiKeyProtected)=(\w+\.ApprovedApiKeyProtected)", "DBMS_LOB.COMPARE($1,$2)=0", Flags);
        sql = sql.Replace("SELECT COALESCE((SELECT origin.Depth", "SELECT COALESCE(MAX((SELECT origin.Depth", StringComparison.OrdinalIgnoreCase)
            .Replace("@TenantScopeKey),MAX(callState.Depth)", "@TenantScopeKey)),MAX(callState.Depth)", StringComparison.OrdinalIgnoreCase);
        // CLOB 不能参与 DISTINCT。先按会话和应用去重，再使用主键读取原始属性。
        if (sql.StartsWith("SELECT DISTINCT app.CenterSessionId, app.UserId, app.ClientId, client.PropertiesJson", StringComparison.OrdinalIgnoreCase))
        {
            sql = "SELECT targets.CenterSessionId, targets.UserId, targets.ClientId, props.PropertiesJson FROM ("
                + sql.Replace("client.PropertiesJson", "client.Id AS AppId", StringComparison.OrdinalIgnoreCase)
                + ") targets JOIN fn_identity_oidc_application props ON props.Id=targets.AppId";
        }
        // Oracle 禁止在带 JSON_TABLE 的查询上加锁。对 UUID 集合使用 JSON_EXISTS，
        // 在同一条带范围谓词的查询中锁定用户或角色，避免先查后锁的时间窗口。
        if (sql.EndsWith("FOR UPDATE", StringComparison.OrdinalIgnoreCase))
        {
            sql = Regex.Replace(sql, @"((?:u\.)?Id) IN \(SELECT HEXTORAW\(REPLACE\(j.Id,'-',''\)\) FROM JSON_TABLE\((@(?:User|Role)IdsJson),[^)]*\) PATH [^)]+\)\) (?:AS )?j\)",
                "JSON_EXISTS($2, '$[*]?(@.lower() == $id)' PASSING LOWER(REGEXP_REPLACE(RAWTOHEX($1),'(.{8})(.{4})(.{4})(.{4})(.{12})','\\1-\\2-\\3-\\4-\\5')) AS \"id\")", Flags);
        }
        return sql;
    }

    internal static string LockPage(string sql, Match locking)
    {
        var from = Regex.Match(sql, @"\sFROM\s+(\w+)\s+(?:(\w+)\s+)?(?=WHERE\s|INNER JOIN\s|LEFT JOIN\s)", Flags);
        if (!from.Success) throw new NotSupportedException("无法确定锁定分页的主表。");
        var target = from.Groups[2].Success ? from.Groups[2].Value : from.Groups[1].Value;
        var depth = 0;
        var where = -1;
        var order = locking.Index;
        for (var i = from.Index; i < locking.Index; i++)
        {
            if (sql[i] == '(') depth++;
            if (sql[i] == ')') depth--;
            if (depth != 0 || !char.IsWhiteSpace(sql[i])) continue;
            if (sql.AsSpan(i + 1).StartsWith("WHERE ", StringComparison.OrdinalIgnoreCase)) where = i;
            if (sql.AsSpan(i + 1).StartsWith("ORDER BY ", StringComparison.OrdinalIgnoreCase)) order = i;
        }
        if (where < 0) throw new NotSupportedException("锁定分页必须保留过滤条件。");
        var id = target + ".Id";
        return $"{sql[..where]} WHERE ({sql[(where + 7)..order]}) AND {id} IN "
            + $"(SELECT {id} {sql[from.Index..locking.Index]} FETCH FIRST {locking.Groups[1]} ROWS ONLY) "
            + $"{sql[order..locking.Index]} FOR UPDATE OF {target}.Id{locking.Groups[2]}";
    }
}
