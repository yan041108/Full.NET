using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Tenancy.Features.ManageTenantEntitlements.Persistence;

/// <summary>权益目录、租户绑定和执行阶段的 Host 作用域 SQL。</summary>
/// <remarks>针对单个租户的语句仍显式绑定目标租户，不能以 Host 作用域代替目标过滤。</remarks>
internal static class TenantEntitlementSql
{
    public static readonly SqlStatement ListCatalog = new(
        "tenancy.entitlements.list_catalog",
        """
        SELECT Id, Code, Name, Description, EntitlementType, IsActive, Version
        FROM fn_tenancy_entitlement_catalog
        ORDER BY Code, Id
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindCatalogById = new(
        "tenancy.entitlements.find_catalog_by_id",
        """
        SELECT Id, Code, Name, Description, EntitlementType, IsActive, Version
        FROM fn_tenancy_entitlement_catalog
        WHERE Id = @EntitlementId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindCatalogByCode = new(
        "tenancy.entitlements.find_catalog_by_code",
        """
        SELECT Id, Code, Name, Description, EntitlementType, IsActive, Version
        FROM fn_tenancy_entitlement_catalog
        WHERE Code = @Code
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertCatalog = new(
        "tenancy.entitlements.insert_catalog",
        """
        INSERT INTO fn_tenancy_entitlement_catalog
            (Id, Code, Name, Description, EntitlementType, IsActive, CreatedAtUtc, UpdatedAtUtc, Version)
        VALUES
            (@Id, @Code, @Name, @Description, @EntitlementType, 1, @CreatedAtUtc, @UpdatedAtUtc, 1)
        """,
        SqlDataScope.HostOnly);

    /// <summary>管理视图保留所有生效窗口；判断当前有效权益时不得直接使用此结果。</summary>
    public static readonly SqlStatement ListBindings = new(
        "tenancy.entitlements.list_bindings",
        """
        SELECT binding.Id,
               binding.TenantId,
               binding.EntitlementId,
               catalog.Code AS EntitlementCode,
               catalog.Name AS EntitlementName,
               binding.EffectiveFromUtc,
               binding.EffectiveToUtc,
               binding.SourcePackageId,
               binding.Version
        FROM fn_tenancy_tenant_entitlement_binding AS binding
        INNER JOIN fn_tenancy_entitlement_catalog AS catalog
            ON catalog.Id = binding.EntitlementId
        WHERE binding.TenantId = @TenantId
        ORDER BY binding.EffectiveFromUtc DESC, binding.Id
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertBinding = new(
        "tenancy.entitlements.insert_binding",
        """
        INSERT INTO fn_tenancy_tenant_entitlement_binding
            (Id, TenantId, EntitlementId, EffectiveFromUtc, EffectiveToUtc,
             SourcePackageId, CreatedAtUtc, UpdatedAtUtc, Version)
        VALUES
            (@Id, @TenantId, @EntitlementId, @EffectiveFromUtc, @EffectiveToUtc,
             @SourcePackageId, @CreatedAtUtc, @UpdatedAtUtc, 1)
        """,
        SqlDataScope.HostOnly);

    /// <summary>仅计入目录仍启用且处于生效窗口的绑定；订阅来源还须有已应用账单和当前有效账期。</summary>
    public static readonly SqlStatement CountActiveFeatureBindings = new(
        "tenancy.entitlements.count_active_feature_bindings",
        """
        SELECT COUNT(1)
        FROM fn_tenancy_tenant_entitlement_binding AS binding
        INNER JOIN fn_tenancy_entitlement_catalog AS catalog
            ON catalog.Id = binding.EntitlementId
        WHERE binding.TenantId = @TenantId
          AND catalog.Code = @EntitlementCode
          AND catalog.IsActive = 1
          AND binding.EffectiveFromUtc <= @NowUtc
          AND (binding.EffectiveToUtc IS NULL OR binding.EffectiveToUtc > @NowUtc)
          AND (binding.SourceSubscriptionId IS NULL OR EXISTS (
              SELECT 1 FROM fn_tenancy_tenant_subscription subscription
              INNER JOIN fn_tenancy_subscription_invoice invoice ON invoice.Id=subscription.Id AND invoice.TenantId=subscription.TenantId
              WHERE subscription.Id=binding.SourceSubscriptionId AND subscription.TenantId=binding.TenantId
                AND invoice.Phase='Applied' AND subscription.Status IN ('Active','Cancelled')
                AND subscription.CurrentPeriodStartUtc<=@NowUtc AND subscription.CurrentPeriodEndUtc>@NowUtc))
        """,
        SqlDataScope.HostOnly);

    /// <summary>选出扫描时无生效绑定的活跃租户；这是回填候选，不是写入结果。</summary>
    public static readonly SqlStatement ListTenantsWithoutActiveBinding = new(
        "tenancy.entitlements.list_tenants_without_active_binding",
        """
        SELECT tenant.Id AS TenantId
        FROM fn_tenancy_tenant AS tenant
        WHERE tenant.LifecycleStatus = @LifecycleStatus
          AND NOT EXISTS (
              SELECT 1
              FROM fn_tenancy_tenant_entitlement_binding AS binding
              WHERE binding.TenantId = tenant.Id
                AND binding.EffectiveFromUtc <= @NowUtc
                AND (binding.EffectiveToUtc IS NULL OR binding.EffectiveToUtc > @NowUtc)
                AND (binding.SourceSubscriptionId IS NULL OR EXISTS (
                    SELECT 1 FROM fn_tenancy_tenant_subscription subscription
                    INNER JOIN fn_tenancy_subscription_invoice invoice ON invoice.Id=subscription.Id AND invoice.TenantId=subscription.TenantId
                    WHERE subscription.Id=binding.SourceSubscriptionId AND subscription.TenantId=binding.TenantId
                      AND invoice.Phase='Applied' AND subscription.Status IN ('Active','Cancelled')
                      AND subscription.CurrentPeriodStartUtc<=@NowUtc AND subscription.CurrentPeriodEndUtc>@NowUtc)))
        ORDER BY tenant.Id
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement GetEnforcementPhase = new(
        "tenancy.settings.get_enforcement_phase",
        """
        SELECT EntitlementEnforcementPhase, Version
        FROM fn_tenancy_settings
        WHERE Id = @SettingsId
        """,
        SqlDataScope.HostOnly);

    /// <summary>只更新版本匹配的设置并递增版本，防止阶段变更覆盖并发写入。</summary>
    public static readonly SqlStatement UpdateEnforcementPhase = new(
        "tenancy.settings.update_enforcement_phase",
        """
        UPDATE fn_tenancy_settings
        SET EntitlementEnforcementPhase = @Phase,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @SettingsId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);
}

internal sealed record TenantEntitlementCatalogRecord(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    string EntitlementType,
    bool IsActive,
    int Version);

internal sealed record TenantEntitlementBindingRecord(
    Guid Id,
    Guid TenantId,
    Guid EntitlementId,
    string EntitlementCode,
    string EntitlementName,
    DateTimeOffset EffectiveFromUtc,
    DateTimeOffset? EffectiveToUtc,
    Guid? SourcePackageId,
    int Version);

internal sealed record TenantEntitlementEnforcementRecord(string EntitlementEnforcementPhase, int Version);
