using Full.NET.Abstractions.Results;
using Full.NET.Data.Abstractions;
using Full.NET.Hosting.Observability;
using Full.NET.Modules.Settings.Contracts;
using Full.NET.Modules.Settings.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Settings.Features.ManageHostConfigEntries;

/// <summary>Host 系统配置项分页列表与详情只读查询。</summary>
internal sealed class HostConfigEntryQueryService(
    IQueryExecutor queryExecutor,
    IOptions<DatabaseOptions> databaseOptions)
{
    /// <summary>分页查询普通 Host 配置项，排除由专用接口管理的诊断策略。</summary>
    /// <param name="page">从 1 开始的页码，小于 1 时按首页处理。</param>
    /// <param name="pageSize">页大小，限制在 1 到 100 之间。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <param name="filter">可选筛选；未指定状态时包含启用和禁用项。</param>
    /// <returns>当前页和匹配总数；没有命中时返回空页，敏感值不回显。</returns>
    public async Task<Result<PagedResult<ConfigEntryResponse>>> ListAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default, HostConfigEntryListFilter? filter = null)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var offset = ((long)page - 1) * pageSize;
        var parameters = new Dictionary<string, object?>
        {
            ["Offset"] = offset, ["PageSize"] = pageSize,
            ["ConfigKey"] = SqlSearchPattern.ContainsLiteral(filter?.ConfigKey),
            ["DisplayName"] = SqlSearchPattern.ContainsLiteral(filter?.DisplayName),
            ["GroupName"] = filter?.GroupName?.Trim() is { Length: > 0 } groupName ? groupName : null,
            ["Status"] = string.IsNullOrWhiteSpace(filter?.Status) ? null : filter.Status.Trim(),
            ["ReservedConfigKey"] = DiagnosticPolicyLimits.ConfigKey,
        };
        var total = await queryExecutor.QuerySingleOrDefaultAsync<long>(
                ConfigEntrySql.CountHostConfigEntriesFiltered,
                parameters,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        var statement = databaseOptions.Value.Provider switch
        {
            DatabaseProvider.SqlServer => ConfigEntrySql.ListHostConfigEntriesSqlServerFiltered,
            DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => ConfigEntrySql.ListHostConfigEntriesMySqlFiltered,
            _ => throw new InvalidOperationException(
                "The configured database provider is not supported."),
        };
        var rows = await queryExecutor.QueryAsync<ConfigEntryRecord>(
                statement,
                parameters,
                cancellationToken)
            .ConfigureAwait(false);
        var items = rows.Select(Map).ToArray();
        return Result<PagedResult<ConfigEntryResponse>>.Success(
            new PagedResult<ConfigEntryResponse>(items, page, pageSize, total));
    }

    /// <summary>按标识查询普通 Host 配置项。</summary>
    /// <param name="configEntryId">配置项标识。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>脱敏后的详情；记录缺失或属于保留配置时均返回未找到。</returns>
    public async Task<Result<ConfigEntryResponse>> GetByIdAsync(
        Guid configEntryId,
        CancellationToken cancellationToken = default)
    {
        var record = await queryExecutor.QuerySingleOrDefaultAsync<ConfigEntryRecord>(
                ConfigEntrySql.FindById,
                SettingsSqlParameters.Create(("ConfigEntryId", configEntryId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (record is null || ReservedHostConfigKeys.IsReserved(record.ConfigKey))
        {
            return NotFound();
        }

        return Result<ConfigEntryResponse>.Success(Map(record));
    }

    /// <summary>按稳定键查询普通 Host 配置项。</summary>
    /// <param name="configKey">配置键；查询前去除首尾空白并转为小写。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>脱敏后的详情；空键、保留键或不存在的键均返回未找到。</returns>
    public async Task<Result<ConfigEntryResponse>> GetByKeyAsync(
        string configKey,
        CancellationToken cancellationToken = default)
    {
        var normalizedKey = configKey?.Trim().ToLowerInvariant() ?? string.Empty;
        if (normalizedKey.Length == 0 || ReservedHostConfigKeys.IsReserved(normalizedKey))
        {
            return NotFound();
        }

        var record = await queryExecutor.QuerySingleOrDefaultAsync<ConfigEntryRecord>(
                ConfigEntrySql.FindByKey,
                SettingsSqlParameters.Create(("ConfigKey", normalizedKey)),
                cancellationToken)
            .ConfigureAwait(false);
        if (record is null || ReservedHostConfigKeys.IsReserved(record.ConfigKey))
        {
            return NotFound();
        }

        return Result<ConfigEntryResponse>.Success(Map(record));
    }

    /// <summary>
    /// 全量配置项列表（不分页），对应 Admin.NET queryConfigList 全量场景，
    /// 供全量消费与导出使用。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>排除诊断策略后的脱敏配置集合，无记录时返回空集合。</returns>
    public async Task<Result<IReadOnlyList<ConfigEntryResponse>>> ListAllAsync(
        CancellationToken cancellationToken = default)
    {
        var rows = await queryExecutor.QueryAsync<ConfigEntryRecord>(
                ConfigEntrySql.ListAllHostConfigEntries,
                SettingsSqlParameters.Create(("ReservedConfigKey", DiagnosticPolicyLimits.ConfigKey)),
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        var items = rows.Select(Map).ToArray();
        return Result<IReadOnlyList<ConfigEntryResponse>>.Success(items);
    }

    /// <summary>
    /// 查询已使用分组名的去重列表，对应 Admin.NET 配置分组下拉。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>普通配置项的非空分组名；没有分组时返回空集合。</returns>
    public async Task<Result<IReadOnlyList<string>>> ListGroupsAsync(
        CancellationToken cancellationToken = default)
    {
        var groups = await queryExecutor.QueryAsync<string>(
                ConfigEntrySql.ListGroups,
                SettingsSqlParameters.Create(("ReservedConfigKey", DiagnosticPolicyLimits.ConfigKey)),
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return Result<IReadOnlyList<string>>.Success(groups.ToArray());
    }

    internal static ConfigEntryResponse Map(ConfigEntryRecord record)
    {
        var hasValue = !string.IsNullOrEmpty(record.Value);
        var value = string.Equals(
                record.ValueKind,
                ConfigValueKinds.Secret,
                StringComparison.Ordinal)
            ? string.Empty
            : record.Value;
        return new(
            record.Id,
            record.ConfigKey,
            record.DisplayName,
            record.Description,
            record.GroupName,
            record.ValueKind,
            value,
            hasValue,
            record.DisplayOrder,
            record.IsActive,
            record.CreatedAtUtc,
            record.UpdatedAtUtc,
            record.Version);
    }

    private static Result<ConfigEntryResponse> NotFound() =>
        Result<ConfigEntryResponse>.Failure(new Error(
            SettingsErrorCodes.ConfigEntryNotFound,
            "The system configuration entry was not found.",
            ErrorType.NotFound));
}

internal sealed record ConfigEntryRecord(
    Guid Id,
    string ConfigKey,
    string DisplayName,
    string? Description,
    string? GroupName,
    string ValueKind,
    string Value,
    int DisplayOrder,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    int Version);

/// <summary>写入路径使用的轻量身份投影，避免把时间戳列误绑到 Dapper 参数。</summary>
internal sealed record ConfigEntryIdentityRecord(
    Guid Id,
    string ConfigKey,
    string DisplayName,
    string? Description,
    string? GroupName,
    string ValueKind,
    string Value,
    int DisplayOrder,
    bool IsActive,
    int Version);

/// <summary>分页列表的显式筛选条件。</summary>
internal sealed record HostConfigEntryListFilter(string? ConfigKey = null, string? DisplayName = null, string? GroupName = null, string? Status = null);
