using Full.NET.Modules.Identity.Contracts;

namespace Full.NET.Modules.Mall;

/// <summary>只能在具备产品准入的租户内使用，浏览商品不自动授予兑换或阅读权限。</summary>
internal sealed class MallAuthorizationContributor : IAuthorizationCatalogContributor
{
    internal const string SubmitAppeal = "mall.appeals.create";
    internal const string Appeals = "mall.appeals.read";
    internal const string ReviewAppeal = "mall.after_sales.approve";
    internal const string Inspect = "mall.orders.inspect";
    internal const string Recover = "mall.orders.recover";
    internal const string Catalog = "mall.catalog.read";
    internal const string Inventory = "mall.inventory.read";
    internal const string Publish = "mall.inventory.publish";
    internal const string Revise = "mall.inventory.revise";
    internal const string Quote = "mall.quotes.create";
    internal const string Place = "mall.orders.create";
    internal const string Orders = "mall.orders.read";
    internal const string Cancel = "mall.orders.cancel";
    internal const string Open = "mall.readings.open";
    internal const string Refund = "mall.orders.refund";
    internal const string Read = "mall.readings.read";
    internal const string Warehouses = "mall.warehouses.manage";
    internal const string PhysicalPublish = "mall.physical_skus.publish";
    internal const string PhysicalCatalog = "mall.physical_catalog.read";
    internal const string PhysicalRevise = "mall.physical_skus.revise";
    internal const string RevealAddress = "mall.addresses.reveal";
    internal const string Ship = "mall.shipments.create";
    internal const string PhysicalSales = "mall.physical_after_sales.create";
    internal const string PhysicalReview = "mall.physical_after_sales.approve";
    internal const string PhysicalReconcile = "mall.physical_inventory.reconcile";

    public AuthorizationModuleDefinition Module { get; } = new("mall", "积分商城", 157);
    public IReadOnlyCollection<PermissionDefinition> Permissions { get; } =
    [
        new(SubmitAppeal, "提交本人数字读物申诉", AuthorizationScope.Tenant),
        new(Appeals, "查看数字读物售后队列", AuthorizationScope.Tenant),
        new(ReviewAppeal, "裁决数字读物申诉及批准退分", AuthorizationScope.Tenant),
        new(Inspect, "核查商城订单及重投记录", AuthorizationScope.Tenant),
        new(Recover, "重投商城未决订单", AuthorizationScope.Tenant),
        new(Catalog, "浏览数字商品", AuthorizationScope.Tenant),
        new(Inventory, "查看商城库存", AuthorizationScope.Tenant),
        new(Publish, "上架数字读物", AuthorizationScope.Tenant),
        new(Revise, "调整单价、供应量及上架状态", AuthorizationScope.Tenant),
        new(Quote, "核对本人兑换报价", AuthorizationScope.Tenant),
        new(Place, "本人确认兑换", AuthorizationScope.Tenant),
        new(Orders, "查看本人兑换订单", AuthorizationScope.Tenant),
        new(Cancel, "取消本人待处理兑换", AuthorizationScope.Tenant),
        new(Open, "首次打开本人未读读物", AuthorizationScope.Tenant),
        new(Refund, "退回本人未打开的读物", AuthorizationScope.Tenant),
        new(Read, "读取本人已打开的读物", AuthorizationScope.Tenant),
        new(Warehouses, "配置实物仓库及其配送和经办范围", AuthorizationScope.Tenant),
        new(PhysicalPublish, "上架实物商品", AuthorizationScope.Tenant),
        new(PhysicalCatalog, "浏览已开放的实物商品", AuthorizationScope.Tenant),
        new(PhysicalRevise, "调整实物单价、库存和上架状态", AuthorizationScope.Tenant),
        new(RevealAddress, "按原仓库读取已扣分订单的收件信息", AuthorizationScope.Tenant),
        new(Ship, "在原仓库登记实物出库凭证", AuthorizationScope.Tenant),
        new(PhysicalSales, "为本人实物订单申请逐件售后", AuthorizationScope.Tenant),
        new(PhysicalReview, "核实原仓拦截和退货质检凭证", AuthorizationScope.Tenant),
        new(PhysicalReconcile, "核对原仓实物库存和履约件", AuthorizationScope.Tenant),
    ];
    public IReadOnlyCollection<NavigationDefinition> Navigation => [];
}
