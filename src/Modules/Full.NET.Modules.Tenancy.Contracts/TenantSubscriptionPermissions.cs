namespace Full.NET.Modules.Tenancy.Contracts;

/// <summary>订阅读取与逐操作权限；Payments 的付款和恢复入口复用对应订阅动作。</summary>
public static class TenancyTenantSubscriptionPermissions
{
    /// <summary>读取租户订阅及其履约状态。</summary>
    public const string Read = "tenancy.tenant_subscriptions.read";
    /// <summary>创建试用或免费订阅。</summary>
    public const string Create = "tenancy.tenant_subscriptions.create";
    /// <summary>取消仍处于可取消状态的订阅。</summary>
    public const string Cancel = "tenancy.tenant_subscriptions.cancel";
    /// <summary>按冻结报价创建付费订阅、续费或更换套餐。</summary>
    public const string Purchase = "tenancy.tenant_subscriptions.purchase";
    /// <summary>为待支付订阅发起结账。</summary>
    public const string Checkout = "tenancy.tenant_subscriptions.checkout";
    /// <summary>接续原资金事实重试订阅履约。</summary>
    public const string FulfillmentRetry = "tenancy.tenant_subscriptions.fulfillment_retry";
}
