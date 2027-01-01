using System.Text.Json;
using Microsoft.Extensions.Options;
using Full.NET.Modules.Identity.Serialization;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Persistence;

namespace Full.NET.Modules.Identity.Features.ManageHostRoles;

/// <summary>Host 角色数据范围读取与更新。</summary>
internal sealed class HostRoleDataScopeService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    IOrganizationUnitProjectionDirectory organizationUnitProjection,
    IClock clock,
    IOptions<DatabaseOptions> databaseOptions)
{
    // 在写入时再次限定目标租户和活动状态，避免把预校验后已失效的组织单元加入角色范围。
    internal static readonly SqlStatement InsertUnitsDistributed = new(
        "identity.insert_role_data_scope_units.distributed",
        """
        INSERT INTO fn_identity_role_data_scope_unit (RoleId, UnitId)
        SELECT @RoleId, UnitId FROM fn_identity_organization_unit_projection
        WHERE TenantId = @TenantId AND IsActive = 1 AND UnitId IN @UnitIds
        """, SqlDataScope.HostOnly);

    public async Task<Result<HostRoleDataScopeResponse>> GetAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        var record = await queryExecutor.QuerySingleOrDefaultAsync<IdentityRoleRecord>(
                IdentitySql.FindHostRoleById,
                IdentitySqlParameters.Create(("RoleId", roleId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (record is null)
        {
            return NotFound();
        }

        var unitIds = await LoadUnitIdsAsync(roleId, cancellationToken).ConfigureAwait(false);
        return Result<HostRoleDataScopeResponse>.Success(Map(record, unitIds));
    }

    public async Task<Result<HostRoleDataScopeResponse>> UpdateAsync(
        Guid roleId,
        UpdateHostRoleDataScopeRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.UnitIds is { Count: > 100 })
            return Result<HostRoleDataScopeResponse>.Failure(new Error(ValidationErrorCodes.Failed,
                "At most 100 organization units are allowed.", ErrorType.Validation));
        var role = await queryExecutor.QuerySingleOrDefaultAsync<IdentityRoleRecord>(
            IdentitySql.FindHostRoleById, IdentitySqlParameters.Create(("RoleId", roleId)), cancellationToken).ConfigureAwait(false);
        if (role is null) return NotFound();
        if (role.IsSystem || role.IsSuperAdministrator) return SystemLocked();
        var validation = await ValidateUpdateRequestAsync(request, cancellationToken)
            .ConfigureAwait(false);
        if (validation is not null)
        {
            return validation;
        }

        return await transaction.ExecuteResultAsync(
                token => UpdateCoreAsync(roleId, request, token),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<Result<HostRoleDataScopeResponse>?> ValidateUpdateRequestAsync(
        UpdateHostRoleDataScopeRequest request,
        CancellationToken cancellationToken)
    {
        var kind = request.DataScopeKind?.Trim() ?? string.Empty;
        if (!RoleDataScopeKinds.AllKinds.Contains(kind, StringComparer.Ordinal))
        {
            return InvalidKind();
        }

        var unitIds = (request.UnitIds ?? [])
            .Distinct()
            .ToArray();
        if (kind == RoleDataScopeKinds.Custom)
        {
            if (request.TenantId is null)
            {
                return TenantContextRequired();
            }

            if (unitIds.Length == 0)
            {
                return CustomUnitsRequired();
            }

            var units = await organizationUnitProjection.FindActiveUnitsAsync(
                request.TenantId.Value, unitIds, cancellationToken).ConfigureAwait(false);
            if (units.Count != unitIds.Length) return UnitNotFound();
        }
        else if (unitIds.Length > 0)
        {
            return InvalidKind();
        }

        return null;
    }

    private async Task<Result<HostRoleDataScopeResponse>> UpdateCoreAsync(
        Guid roleId,
        UpdateHostRoleDataScopeRequest request,
        CancellationToken cancellationToken)
    {
        var record = await queryExecutor.QuerySingleOrDefaultAsync<IdentityRoleRecord>(
                IdentitySql.FindHostRoleById,
                IdentitySqlParameters.Create(("RoleId", roleId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (record is null)
        {
            return NotFound();
        }

        if (record.IsSystem || record.IsSuperAdministrator)
        {
            return SystemLocked();
        }

        var kind = request.DataScopeKind?.Trim() ?? string.Empty;
        var unitIds = (request.UnitIds ?? [])
            .Distinct()
            .ToArray();

        var now = clock.UtcNow;
        var affectedRows = await commandExecutor.ExecuteAsync(
                IdentitySql.UpdateRoleDataScopeKind,
                IdentitySqlParameters.Create(
                    ("RoleId", roleId),
                    ("DataScopeKind", kind),
                    ("UpdatedAtUtc", now),
                    ("Version", request.Version)),
                cancellationToken)
            .ConfigureAwait(false);
        if (affectedRows == 0)
        {
            return VersionConflict();
        }

        await commandExecutor.ExecuteAsync(
                IdentitySql.DeleteRoleDataScopeUnits,
                IdentitySqlParameters.Create(("RoleId", roleId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (unitIds.Length > 0)
        {
            var provider = databaseOptions.Value.Provider;
            var insert = SqlStatementSelector.SelectReference(provider, IdentitySql.InsertRoleDataScopeUnitsSqlServer,
                IdentitySql.InsertRoleDataScopeUnitsMySql, distributedReference: InsertUnitsDistributed);
            var distributed = provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase;
            var parameters = distributed
                ? IdentitySqlParameters.Create(("RoleId", roleId), ("TenantId", request.TenantId), ("UnitIds", unitIds))
                : IdentitySqlParameters.Create(("RoleId", roleId),
                    ("UnitIdsJson", JsonSerializer.Serialize(unitIds, IdentityJsonSerializerContext.Default.GuidArray)));
            var inserted = await commandExecutor.ExecuteAsync(insert, parameters, cancellationToken).ConfigureAwait(false);
            if (distributed && inserted != unitIds.Length) return UnitNotFound();
        }

        return await GetAsync(roleId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<Guid>> LoadUnitIdsAsync(
        Guid roleId,
        CancellationToken cancellationToken) =>
        (await queryExecutor.QueryAsync<Guid>(
                IdentitySql.GetRoleDataScopeUnitIds,
                IdentitySqlParameters.Create(("RoleId", roleId)),
                cancellationToken)
            .ConfigureAwait(false)).ToArray();

    private static HostRoleDataScopeResponse Map(
        IdentityRoleRecord record,
        IReadOnlyList<Guid> unitIds) =>
        new(record.Id, record.DataScopeKind, unitIds, record.Version);

    private static Result<HostRoleDataScopeResponse> NotFound() =>
        Result<HostRoleDataScopeResponse>.Failure(new Error(
            IdentityErrorCodes.RoleNotFound,
            "The host role was not found.",
            ErrorType.NotFound));

    private static Result<HostRoleDataScopeResponse> SystemLocked() =>
        Result<HostRoleDataScopeResponse>.Failure(new Error(
            IdentityErrorCodes.RoleSystemLocked,
            "System roles cannot change data scope.",
            ErrorType.Conflict));

    private static Result<HostRoleDataScopeResponse> InvalidKind() =>
        Result<HostRoleDataScopeResponse>.Failure(new Error(
            IdentityErrorCodes.DataScopeInvalidKind,
            "The data scope kind is invalid.",
            ErrorType.Validation));

    private static Result<HostRoleDataScopeResponse> CustomUnitsRequired() =>
        Result<HostRoleDataScopeResponse>.Failure(new Error(
            IdentityErrorCodes.DataScopeCustomUnitsRequired,
            "Custom data scope requires at least one organization unit.",
            ErrorType.Validation));

    private static Result<HostRoleDataScopeResponse> TenantContextRequired() =>
        Result<HostRoleDataScopeResponse>.Failure(new Error(
            IdentityErrorCodes.DataScopeTenantContextRequired,
            "Custom data scope requires an explicit target tenant.",
            ErrorType.Validation));

    private static Result<HostRoleDataScopeResponse> UnitNotFound() =>
        Result<HostRoleDataScopeResponse>.Failure(new Error(
            IdentityErrorCodes.DataScopeUnitNotFound,
            "One or more organization units were not found.",
            ErrorType.NotFound));

    private static Result<HostRoleDataScopeResponse> VersionConflict() =>
        Result<HostRoleDataScopeResponse>.Failure(new Error(
            IdentityErrorCodes.ProfileVersionConflict,
            "The host role changed concurrently.",
            ErrorType.Conflict));
}
