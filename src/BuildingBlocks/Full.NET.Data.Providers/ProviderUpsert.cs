using System.Text.RegularExpressions;

namespace Full.NET.Data.Providers;

/// <summary>将已知的唯一键冲突策略转换为原子写操作。未知冲突策略不允许退化为忽略写入。</summary>
internal static class ProviderUpsert
{
    internal static string Render(string sql, bool oracle)
    {
        if (sql.StartsWith("DO LAST_INSERT_ID(0);", StringComparison.OrdinalIgnoreCase)
            && sql.Contains("INSERT INTO fn_serialnumbers_counter", StringComparison.OrdinalIgnoreCase))
            return Counter(sql.Contains("@TenantId", StringComparison.Ordinal), oracle);
        int index = sql.IndexOf("ON DUPLICATE KEY UPDATE", StringComparison.OrdinalIgnoreCase);
        if (index < 0) return sql;

        var insert = sql[..index].TrimEnd();
        var match = Regex.Match(insert, @"^INSERT\s+INTO\s+(fn_\w+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var table = match.Groups[1].Value;
        var (keys, assignments, condition) = table switch
        {
            "fn_ai_budget_scope" => ("ScopeKey", "ScopeKey=@ScopeKey", ""),
            "fn_ai_agent_worker_instance" => ("InstanceId", "LastHeartbeatAtUtc=@LastHeartbeatAtUtc, RuntimeVersion=@RuntimeVersion, HostProfile=@HostProfile", ""),
            "fn_jobs_worker_instance" => ("InstanceId", "LastHeartbeatAtUtc=@LastHeartbeatAtUtc, WorkerVersion=@WorkerVersion", ""),
            "fn_notifications_wechat_miniprogram_subscription" => ("BindingId,TemplateId", "StatusKey=@StatusKey, AuthorizedAtUtc=@AuthorizedAtUtc", ""),
            "fn_auditing_details_cleanup_state" => ("StateKey", "OldestExpiredAtUtc=@OldestExpiredAtUtc, LastSuccessfulCleanupAtUtc=@ObservedAtUtc", "LastSuccessfulCleanupAtUtc < @ObservedAtUtc"),
            "fn_identity_organization_user_unit_projection" => ("TenantId,AssignmentId", "UserId=@UserId, UnitId=@UnitId, IsActive=@IsActive, SourceUpdatedAtUtc=@SourceUpdatedAtUtc, SourceVersion=@SourceVersion", "SourceVersion < @SourceVersion"),
            _ => throw new NotSupportedException("当前语句没有登记冲突键和更新策略。")
        };

        if (!oracle)
        {
            string where = condition.Length == 0 ? "" : $" WHERE {table}.{condition}";
            return $"{insert} ON CONFLICT ({keys}) DO UPDATE SET {assignments}{where}";
        }

        // 冲突处理保留业务键和来源版本，避免覆盖已更新的投影。
        var filter = string.Join(" AND ", keys.Split(',').Select(key => key == "StateKey" ? "StateKey=1" : $"{key}=@{key}"));
        var guard = condition.Length == 0 ? "" : " AND " + condition;
        return $"BEGIN {insert}; EXCEPTION WHEN DUP_VAL_ON_INDEX THEN UPDATE {table} SET {assignments} WHERE {filter}{guard}; END;";
    }

    private static string Counter(bool tenant, bool oracle)
    {
        var owner = tenant ? "@TenantId" : "NULL";
        var insert = $"""
            INSERT INTO fn_serialnumbers_counter (Id, RuleId, TenantId, ResetBucket, LastValue, UpdatedAtUtc)
            VALUES (@CounterId, @RuleId, {owner}, @ResetBucket, @MinimumValue, @UpdatedAtUtc)
            """;
        if (!oracle)
            return insert + """

                ON CONFLICT (ScopeTenantKey, RuleId, ResetBucket)
                DO UPDATE SET LastValue=fn_serialnumbers_counter.LastValue+1, UpdatedAtUtc=@UpdatedAtUtc
                WHERE fn_serialnumbers_counter.LastValue < @MaximumValue
                RETURNING LastValue AS Value
                """;
        var scope = tenant ? "TenantId=@TenantId" : "TenantId IS NULL";
        return $"""
            DECLARE n NUMBER;
            BEGIN
                BEGIN
                    {insert} RETURNING LastValue INTO n;
                EXCEPTION WHEN DUP_VAL_ON_INDEX THEN
                    UPDATE fn_serialnumbers_counter SET LastValue=LastValue+1, UpdatedAtUtc=@UpdatedAtUtc
                    WHERE RuleId=@RuleId AND {scope} AND ResetBucket=@ResetBucket AND LastValue < @MaximumValue
                    RETURNING LastValue INTO n;
                    IF SQL%ROWCOUNT=0 THEN n:=NULL; END IF;
                END;
                OPEN :fn_result FOR SELECT CAST(n AS NUMBER(19)) AS Value FROM dual WHERE n IS NOT NULL;
            END;
            """;
    }
}
