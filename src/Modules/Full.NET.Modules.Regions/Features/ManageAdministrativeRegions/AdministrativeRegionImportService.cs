using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Regions.Contracts;
using Full.NET.Modules.Regions.Domain;
using Full.NET.Modules.Regions.Persistence;
using Full.NET.Modules.Regions.Serialization;

namespace Full.NET.Modules.Regions.Features.ManageAdministrativeRegions;

/// <summary>行政区域数据集导入预览与应用服务。</summary>
internal sealed class AdministrativeRegionImportService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    IClock clock,
    IIdGenerator idGenerator)
{
    /// <summary>预览导入差异，不写入数据库。</summary>
    /// <param name="request">数据集及合并或替换模式。</param>
    /// <param name="cancellationToken">操作取消令牌。</param>
    /// <returns>差异和绑定当前树修订号的令牌；数据集版本已存在或最终树不合法时返回失败。</returns>
    public async Task<Result<ImportAdministrativeRegionsPreviewResponse>> PreviewAsync(
        ImportAdministrativeRegionsRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidateRequestShell(request, out var mergeMode, out var validationError))
        {
            return Result<ImportAdministrativeRegionsPreviewResponse>.Failure(validationError!);
        }

        // 先读版本再读树，期间提交的写入会使本次预览失效，不能把旧差异绑定到新版本。
        var revision = await ReadTreeRevisionAsync(cancellationToken).ConfigureAwait(false);
        if (await DatasetVersionExistsAsync(request, cancellationToken).ConfigureAwait(false))
        {
            return Result<ImportAdministrativeRegionsPreviewResponse>.Failure(DuplicateDataset());
        }

        var (existingByCode, _) = await LoadImportSnapshotAsync(cancellationToken).ConfigureAwait(false);
        var (normalizedItems, skippedCount) = NormalizeImportItems(request.Items, existingByCode);
        var invalid = ValidateImport(existingByCode, normalizedItems, mergeMode, skippedCount);
        if (invalid is not null)
        {
            return Result<ImportAdministrativeRegionsPreviewResponse>.Failure(invalid);
        }

        var diff = AdministrativeRegionImportDiffEngine.Compute(existingByCode, normalizedItems, mergeMode, skippedCount);
        return Result<ImportAdministrativeRegionsPreviewResponse>.Success(
            new(diff.Added, diff.Updated, diff.Removed, diff.SkippedCount, PreviewToken(request, revision)));
    }

    /// <summary>校验并应用导入数据集，同时记录清单。</summary>
    /// <param name="application">与预览一致的数据集和预览令牌。</param>
    /// <param name="actorUserId">写入清单的操作者标识。</param>
    /// <param name="cancellationToken">操作取消令牌。</param>
    /// <returns>实际应用的计数及清单；输入或区域树已变更时须重新预览。</returns>
    /// <remarks>区域写入和清单共用本地事务；重复提交已应用版本不会作为幂等成功回放。</remarks>
    public Task<Result<ImportAdministrativeRegionsApplyResponse>> ApplyAsync(
        ImportAdministrativeRegionsApplyRequest application,
        Guid actorUserId,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(
            token => ApplyCoreAsync(application, actorUserId, token),
            cancellationToken);

    private async Task<Result<ImportAdministrativeRegionsApplyResponse>> ApplyCoreAsync(
        ImportAdministrativeRegionsApplyRequest application,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        var request = application.Dataset;
        if (request is null || application.PreviewToken is not { Length: 64 } token || !token.All(char.IsAsciiHexDigit))
        {
            return Result<ImportAdministrativeRegionsApplyResponse>.Failure(
                new Error(RegionsErrorCodes.ImportInvalid, "A valid import preview is required.", ErrorType.Validation));
        }

        if (!TryValidateRequestShell(request, out var mergeMode, out var validationError))
        {
            return Result<ImportAdministrativeRegionsApplyResponse>.Failure(validationError!);
        }

        // 比较并递增同一行，成功后持锁至区域和清单一起提交，空树或并发新增也不会漏检。
        var revision = await ReadTreeRevisionAsync(cancellationToken).ConfigureAwait(false);
        if (!string.Equals(token, PreviewToken(request, revision), StringComparison.Ordinal)
            || await commandExecutor.ExecuteAsync(AdministrativeRegionSql.TryAdvanceTreeRevision,
                RegionsSqlParameters.Create(("Revision", revision)), cancellationToken).ConfigureAwait(false) != 1)
        {
            return Result<ImportAdministrativeRegionsApplyResponse>.Failure(
                new Error(RegionsErrorCodes.ConcurrencyConflict, "Import preview is stale.", ErrorType.Conflict));
        }

        if (await DatasetVersionExistsAsync(request, cancellationToken).ConfigureAwait(false))
        {
            return Result<ImportAdministrativeRegionsApplyResponse>.Failure(DuplicateDataset());
        }

        var (existingByCode, codeToId) = await LoadImportSnapshotAsync(cancellationToken).ConfigureAwait(false);
        var (normalizedItems, skippedCount) = NormalizeImportItems(request.Items, existingByCode);
        var invalid = ValidateImport(existingByCode, normalizedItems, mergeMode, skippedCount);
        if (invalid is not null)
        {
            return Result<ImportAdministrativeRegionsApplyResponse>.Failure(invalid);
        }

        var preview = AdministrativeRegionImportDiffEngine.Compute(existingByCode, normalizedItems, mergeMode, skippedCount);
        var now = clock.UtcNow;
        var addedCount = 0;
        var updatedCount = 0;

        var changedCodes = preview.Updated.Select(row => row.Code).ToHashSet(StringComparer.Ordinal);
        foreach (var item in ParentFirst(normalizedItems))
        {
            var parentId = item.ParentCode is null ? (Guid?)null : codeToId[item.ParentCode];
            if (!existingByCode.ContainsKey(item.Code))
            {
                var id = idGenerator.NewId();
                await commandExecutor.ExecuteAsync(
                        AdministrativeRegionSql.Insert,
                        RegionsSqlParameters.Create(
                            ("Id", id),
                            ("ParentId", parentId),
                            ("Code", item.Code),
                            ("Name", item.Name),
                            ("ShortName", item.ShortName),
                            ("MergerName", item.MergerName),
                            ("ZipCode", item.ZipCode),
                            ("CityCode", item.CityCode),
                            ("Level", item.Level),
                            ("RegionType", item.RegionType),
                            ("PinYin", item.PinYin),
                            ("Longitude", item.Longitude),
                            ("Latitude", item.Latitude),
                            ("DisplayOrder", item.DisplayOrder),
                            ("Remark", null),
                            ("CreatedAtUtc", now),
                            ("Version", 1)),
                        cancellationToken)
                    .ConfigureAwait(false);
                codeToId[item.Code] = id;
                addedCount++;
                continue;
            }

            // 未变更的记录不能递增版本或计入更新数，保证应用结果与预览一致。
            if (!changedCodes.Contains(item.Code))
            {
                continue;
            }

            var regionId = codeToId[item.Code];
            await commandExecutor.ExecuteAsync(
                    AdministrativeRegionSql.UpdateImport,
                    RegionsSqlParameters.Create(
                        ("Id", regionId),
                        ("ParentId", parentId),
                        ("Name", item.Name),
                        ("ShortName", item.ShortName),
                        ("MergerName", item.MergerName),
                        ("ZipCode", item.ZipCode),
                        ("CityCode", item.CityCode),
                        ("Level", item.Level),
                        ("RegionType", item.RegionType),
                        ("PinYin", item.PinYin),
                        ("Longitude", item.Longitude),
                        ("Latitude", item.Latitude),
                        ("DisplayOrder", item.DisplayOrder),
                        ("UpdatedAtUtc", now)),
                    cancellationToken)
                .ConfigureAwait(false);
            updatedCount++;
        }

        var removedCount = 0;
        if (string.Equals(mergeMode, AdministrativeRegionImportMergeModes.Replace, StringComparison.Ordinal)
            && preview.Removed.Count > 0)
        {
            var batches = preview.Removed.Select(item => item.Code).Chunk(500).ToArray();
            // 先断开待移除节点的父链，再按批次删除，避免外键检查依赖语句内部或批次之间的行顺序。
            foreach (var batch in batches)
            {
                await commandExecutor.ExecuteAsync(AdministrativeRegionSql.DetachParentsByCodes,
                    RegionsSqlParameters.Create(("Codes", batch)), cancellationToken).ConfigureAwait(false);
            }

            foreach (var batch in batches)
            {
                removedCount += await commandExecutor.ExecuteAsync(
                        AdministrativeRegionSql.DeleteByCodes,
                        RegionsSqlParameters.Create(("Codes", batch)), cancellationToken)
                    .ConfigureAwait(false);
            }

            if (removedCount != preview.Removed.Count)
            {
                throw new InvalidOperationException("The import did not remove all reviewed regions.");
            }
        }

        var manifestId = idGenerator.NewId();
        var appliedAt = clock.UtcNow;
        await commandExecutor.ExecuteAsync(
                AdministrativeRegionSql.InsertManifest,
                RegionsSqlParameters.Create(
                    ("Id", manifestId),
                    ("DatasetKey", request.DatasetKey.Trim()),
                    ("DatasetVersion", request.DatasetVersion.Trim()),
                    ("SourceDigest", request.SourceDigest.Trim()),
                    ("RecordCount", normalizedItems.Count),
                    ("AppliedAtUtc", appliedAt),
                    ("AppliedByUserId", actorUserId)),
                cancellationToken)
            .ConfigureAwait(false);

        return Result<ImportAdministrativeRegionsApplyResponse>.Success(
            new ImportAdministrativeRegionsApplyResponse(
                addedCount,
                updatedCount,
                removedCount,
                skippedCount,
                new AdministrativeRegionDatasetManifestResponse(
                    manifestId,
                    request.DatasetKey.Trim(),
                    request.DatasetVersion.Trim(),
                    request.SourceDigest.Trim(),
                    normalizedItems.Count,
                    appliedAt,
                    actorUserId)));
    }

    /// <summary>绑定完整输入与版本，不能仅信任调用方提供的文件摘要。令牌用于并发校验，权限由端点独立检查。</summary>
    private static string PreviewToken(ImportAdministrativeRegionsRequest request, long revision)
    {
        Span<byte> version = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(version, revision);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(version);
        hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(request,
            RegionsJsonSerializerContext.Default.ImportAdministrativeRegionsRequest));
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private async Task<long> ReadTreeRevisionAsync(CancellationToken cancellationToken)
    {
        var revision = await queryExecutor.QuerySingleOrDefaultAsync<long>(
            AdministrativeRegionSql.GetTreeRevision, cancellationToken: cancellationToken).ConfigureAwait(false);
        return revision > 0 ? revision : throw new InvalidOperationException("Administrative region tree revision is missing.");
    }

    private async Task<bool> DatasetVersionExistsAsync(
        ImportAdministrativeRegionsRequest request, CancellationToken cancellationToken) =>
        await queryExecutor.QuerySingleOrDefaultAsync<long>(AdministrativeRegionSql.CountDatasetVersion,
            RegionsSqlParameters.Create(("DatasetKey", request.DatasetKey.Trim()), ("DatasetVersion", request.DatasetVersion.Trim())),
            cancellationToken).ConfigureAwait(false) != 0;

    private static Error DuplicateDataset() =>
        new(RegionsErrorCodes.DatasetVersionExists, "Dataset version has already been applied.", ErrorType.Conflict);

    private async Task<(Dictionary<string, AdministrativeRegionDiffSnapshot> Existing, Dictionary<string, Guid> Ids)>
        LoadImportSnapshotAsync(CancellationToken cancellationToken)
    {
        // 一次模块内快照同时提供预览、父编码与 Id 映射，避免逐行回源及应用时重复全表读取。
        var records = await queryExecutor.QueryAsync<AdministrativeRegionRecord>(
            AdministrativeRegionSql.ListImportSnapshot, cancellationToken: cancellationToken).ConfigureAwait(false);
        var codes = records.ToDictionary(row => row.Id, row => row.Code);
        var snapshots = new Dictionary<string, AdministrativeRegionDiffSnapshot>(StringComparer.Ordinal);
        foreach (var row in records)
            snapshots[row.Code] = new(row.Code, row.Name, row.ShortName, row.MergerName, row.ZipCode,
                row.CityCode, row.Level, row.RegionType, row.PinYin, row.Longitude, row.Latitude,
                row.DisplayOrder, row.ParentId is { } parentId ? codes.GetValueOrDefault(parentId) : null);
        return (snapshots, records.ToDictionary(row => row.Code, row => row.Id, StringComparer.Ordinal));
    }

    private static (List<AdministrativeRegionDiffSnapshot> Items, int SkippedCount) NormalizeImportItems(
        IReadOnlyList<ImportAdministrativeRegionItem> items,
        IReadOnlyDictionary<string, AdministrativeRegionDiffSnapshot> existingByCode)
    {
        var normalized = new List<AdministrativeRegionDiffSnapshot>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var skipped = 0;
        foreach (var item in items)
        {
            if (item is null || !AdministrativeRegionCodeRules.TryNormalize(item.Code, out var code)
                || string.IsNullOrWhiteSpace(item.Name)
                || !AdministrativeRegionCodeRules.IsValidLevel(item.Level))
            {
                skipped++;
                continue;
            }

            if (!seen.Add(code))
            {
                skipped++;
                continue;
            }

            string? parentCode = null;
            if (!string.IsNullOrWhiteSpace(item.ParentCode))
            {
                if (!AdministrativeRegionCodeRules.TryNormalize(item.ParentCode, out var normalizedParent))
                {
                    skipped++;
                    continue;
                }

                parentCode = normalizedParent;
            }

            normalized.Add(new AdministrativeRegionDiffSnapshot(
                code,
                item.Name.Trim(),
                TrimOptional(item.ShortName),
                TrimOptional(item.MergerName),
                TrimOptional(item.ZipCode),
                TrimOptional(item.CityCode),
                item.Level,
                TrimOptional(item.RegionType),
                TrimOptional(item.PinYin),
                item.Longitude,
                item.Latitude,
                item.DisplayOrder ?? (existingByCode.TryGetValue(code, out var existing)
                    ? existing.DisplayOrder
                    : 0),
                parentCode));
        }

        return (normalized, skipped);
    }

    /// <summary>预览和应用使用相同的最终树，替换时不能把跳过的无效项解释成删除指令。</summary>
    private static Error? ValidateImport(
        IReadOnlyDictionary<string, AdministrativeRegionDiffSnapshot> existing,
        IReadOnlyList<AdministrativeRegionDiffSnapshot> items,
        string mergeMode,
        int skipped)
    {
        var replace = mergeMode == AdministrativeRegionImportMergeModes.Replace;
        if (items.Count == 0 || (replace && skipped != 0))
        {
            return new Error(RegionsErrorCodes.ImportInvalid,
                "Import has no valid items or replacement would skip items.", ErrorType.Validation);
        }

        // 合并保留未提交的父链；替换后所有父级必须仍在本次数据集中。
        var links = new Dictionary<string, ImportRegionItemSnapshot>(StringComparer.Ordinal);
        if (!replace)
        {
            foreach (var row in existing.Values)
            {
                links[row.Code] = new(row.Code, row.ParentCode);
            }
        }

        foreach (var row in items)
        {
            links[row.Code] = new(row.Code, row.ParentCode);
        }

        if (items.Any(row => row.ParentCode is not null && !links.ContainsKey(row.ParentCode)))
        {
            return new Error(RegionsErrorCodes.ImportParentUnresolved,
                "Import parent could not be resolved.", ErrorType.Validation);
        }

        return AdministrativeRegionTreeRules.ImportWouldCreateCycle(links)
            ? new Error(RegionsErrorCodes.ImportInvalid, "Import dataset contains parent cycles.", ErrorType.Validation)
            : null;
    }

    /// <summary>校验无环后按父链写入，不依赖文件行顺序或层级排序推断父记录已存在。</summary>
    private static IEnumerable<AdministrativeRegionDiffSnapshot> ParentFirst(
        IReadOnlyList<AdministrativeRegionDiffSnapshot> items)
    {
        var byCode = items.ToDictionary(item => item.Code, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var chain = new Stack<AdministrativeRegionDiffSnapshot>();
        foreach (var item in items)
        {
            var current = item;
            while (seen.Add(current.Code))
            {
                chain.Push(current);
                if (current.ParentCode is null || !byCode.TryGetValue(current.ParentCode, out var parent))
                {
                    break;
                }

                current = parent;
            }

            while (chain.TryPop(out var row))
            {
                yield return row;
            }
        }
    }

    private static bool TryValidateRequestShell(
        ImportAdministrativeRegionsRequest request,
        out string mergeMode,
        out Error? validationError)
    {
        mergeMode = request.MergeMode?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(request.DatasetKey)
            || string.IsNullOrWhiteSpace(request.DatasetVersion)
            || string.IsNullOrWhiteSpace(request.SourceDigest)
            || request.Items is null
            || request.Items.Count == 0)
        {
            validationError = new Error(
                RegionsErrorCodes.ImportInvalid,
                "Import request is invalid.",
                ErrorType.Validation);
            return false;
        }

        if (!DatasetVersionSortKey.TryParse(request.DatasetVersion, out _))
        {
            validationError = new Error(
                RegionsErrorCodes.ImportInvalid,
                "Dataset version format is invalid.",
                ErrorType.Validation);
            return false;
        }

        if (!string.Equals(mergeMode, AdministrativeRegionImportMergeModes.Merge, StringComparison.Ordinal)
            && !string.Equals(mergeMode, AdministrativeRegionImportMergeModes.Replace, StringComparison.Ordinal))
        {
            validationError = new Error(
                RegionsErrorCodes.ImportInvalid,
                "Merge mode must be merge or replace.",
                ErrorType.Validation);
            return false;
        }

        validationError = null;
        return true;
    }

    private static string? TrimOptional(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

}
