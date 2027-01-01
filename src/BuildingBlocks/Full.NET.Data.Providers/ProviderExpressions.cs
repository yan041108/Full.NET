using System.Text.RegularExpressions;

namespace Full.NET.Data.Providers;

/// <summary>在字符串和注释被隔离后处理模块使用的函数。只翻译内置参数形状，未知形状交由数据库拒绝。</summary>
internal static class ProviderExpressions
{
    private const RegexOptions Flags = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex Function = new(@"\b(IF|JSON_VALID|JSON_UNQUOTE|JSON_EXTRACT|JSON_QUOTE|JSON_CONTAINS|UUID_TO_BIN|IS_UUID|SHA2|HEX|RIGHT|CHAR_LENGTH|OCTET_LENGTH|CONCAT|SUBSTRING|CONVERT|CAST)\(", Flags);

    internal static string Render(string sql, bool oracle)
    {
        sql = Regex.Replace(sql, @"\bBINARY\s+(?=[@\w\x1f])", "", Flags);
        sql = Regex.Replace(sql, @" COLLATE utf8mb4_bin\b", oracle ? " COLLATE BINARY" : " COLLATE \"C\"", Flags);
        sql = Regex.Replace(sql, @"DATE_ADD\(\s*@FromUtc,\s*INTERVAL FLOOR\(TIMESTAMPDIFF\(MINUTE,\s*@FromUtc,\s*(\w+)\) / @BucketMinutes\) \* @BucketMinutes MINUTE\s*\)",
            oracle
                ? "(@FromUtc + NUMTODSINTERVAL(FLOOR(((CAST($1 AS DATE)-CAST(@FromUtc AS DATE))*1440)/@BucketMinutes)*@BucketMinutes,'MINUTE'))"
                : "(@FromUtc + FLOOR(EXTRACT(EPOCH FROM ($1-@FromUtc))/(60*@BucketMinutes))*@BucketMinutes*INTERVAL '1 minute')", Flags);
        return Rewrite(sql, oracle);
    }

    // 只在当前函数的顶层分隔实参，保留嵌套 CASE、子查询与表达式中的逗号。
    private static string Rewrite(string sql, bool oracle)
    {
        var first = Function.Match(sql);
        if (!first.Success) return sql;
        var result = new System.Text.StringBuilder(sql.Length);
        var cursor = 0;
        for (var match = first; match.Success; match = Function.Match(sql, cursor))
        {
            result.Append(sql, cursor, match.Index - cursor);
            var start = match.Index + match.Length;
            var depth = 1;
            var args = new List<string>();
            for (cursor = start; cursor < sql.Length; cursor++)
            {
                var ch = sql[cursor];
                if (ch == '(') depth++;
                if (ch == ')') depth--;
                if (depth == 0 || (depth == 1 && ch == ','))
                {
                    args.Add(Rewrite(sql[start..cursor].Trim(), oracle));
                    start = cursor + 1;
                    if (depth == 0) break;
                }
            }
            if (depth != 0) throw new NotSupportedException("SQL 函数括号不匹配。");
            cursor++;
            var name = match.Groups[1].Value.ToUpperInvariant();
            var arg = args[0];
            var expression = name switch
            {
                "IF" when arg.Contains(" IS JSON ", StringComparison.Ordinal) => $"(CASE WHEN {arg}=1 THEN {args[1]} ELSE {args[2]} END)",
                "IF" when args.Count == 3 => $"(CASE WHEN {arg} THEN {args[1]} ELSE {args[2]} END)",
                "JSON_VALID" => $"(CASE WHEN {arg} IS JSON THEN 1 ELSE 0 END)",
                "JSON_UNQUOTE" or "JSON_QUOTE" => arg,
                "JSON_EXTRACT" => $"JSON_VALUE({arg}, {args[1]} NULL ON ERROR)",
                "JSON_CONTAINS" when args.Count == 3 && args[1].StartsWith('@') =>
                    StringMembershipAtPath(arg, args[1], args[2], oracle),
                "JSON_CONTAINS" => oracle
                    ? $"EXISTS (SELECT 1 FROM JSON_TABLE({arg}, '$[*]' COLUMNS (uri VARCHAR2(4000) PATH '$')) uris WHERE uris.uri={args[1]})"
                    : $"(CAST({arg} AS jsonb) @> jsonb_build_array(CAST({args[1]} AS text)))",
                "IS_UUID" => $"(CASE WHEN REGEXP_LIKE({arg}, '^[a-fA-F0-9]{{8}}(-[a-fA-F0-9]{{4}}){{3}}-[a-fA-F0-9]{{12}}$') THEN 1 ELSE 0 END)",
                "UUID_TO_BIN" when args.Count == 1 || args[1] == "0" => oracle
                    ? $"HEXTORAW(REPLACE({arg},'-',''))" : $"CAST({arg} AS uuid)",
                "CAST" when arg.EndsWith(" AS BINARY", StringComparison.OrdinalIgnoreCase) => arg[..^10],
                "CAST" when arg.EndsWith(" AS BINARY(16)", StringComparison.OrdinalIgnoreCase) =>
                    $"CAST({arg[..^14]} AS {(oracle ? "RAW(16)" : "uuid")})",
                "CONVERT" when arg.EndsWith(" USING utf8mb4", StringComparison.OrdinalIgnoreCase) =>
                    oracle ? arg[..^14] : $"convert_to({arg[..^14]},'UTF8')",
                "SHA2" when args[1] == "256" => oracle
                    ? $"LOWER(RAWTOHEX(DBMS_CRYPTO.HASH({arg},4)))" : $"encode(sha256({arg}),'hex')",
                "HEX" => oracle ? $"RAWTOHEX({arg})" : $"upper(replace({arg}::text,'-',''))",
                // PostgreSQL 的 CONCAT 接收多态参数，空搜索词无法靠 LIKE 比较推断出文本类型。
                "CONCAT" when !oracle => "CONCAT(" + string.Join(", ", args.Select(value =>
                    value.StartsWith('@') && value.Skip(1).All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_')
                        ? $"CAST({value} AS text)" : value)) + ")",
                "CONCAT" when oracle => $"({string.Join(" || ", args)})",
                "RIGHT" when oracle => $"SUBSTR({arg},-{args[1]})",
                "CHAR_LENGTH" when oracle => $"LENGTH({arg})",
                "OCTET_LENGTH" when oracle => arg.EndsWith("Payload", StringComparison.OrdinalIgnoreCase)
                    ? $"DBMS_LOB.GETLENGTH({arg})" : $"LENGTHB({arg})",
                "SUBSTRING" when oracle && arg.EndsWith(".Payload", StringComparison.OrdinalIgnoreCase) =>
                    $"CASE WHEN DBMS_LOB.GETLENGTH({arg}) <= {args[2]} THEN {arg} END",
                "SUBSTRING" when oracle => $"SUBSTR({string.Join(",", args)})",
                _ => match.Value + string.Join(", ", args) + ")"
            };
            if (name == "JSON_CONTAINS" && sql.AsSpan(cursor).StartsWith("=1", StringComparison.Ordinal)) cursor += 2;
            result.Append(expression);
        }
        return result.Append(sql, cursor, sql.Length - cursor).ToString();
    }

    // 带路径的字符串成员判断先定位数组，保留工作流协作授权中的固定成员筛选。
    private static string StringMembershipAtPath(string source, string member, string path, bool oracle) =>
        oracle
            ? $"EXISTS (SELECT 1 FROM JSON_TABLE(JSON_QUERY({source}, {path} RETURNING CLOB), '$[*]' COLUMNS (memberValue VARCHAR2(4000) PATH '$')) members WHERE members.memberValue={member})"
            : $"(jsonb_path_query_first(CAST({source} AS jsonb), CAST({path} AS jsonpath)) @> jsonb_build_array(CAST({member} AS text)))";
}
