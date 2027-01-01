using Full.NET.Abstractions.Messaging;
using Full.NET.Modularity.Modules;
using Full.NET.Modules.Growth.Features;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Growth.Serialization;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Workflow.Contracts;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Growth;

/// <summary>增长模块负责签到、每日任务事实和奖励状态。只有积分模块能维护钱包与预算。</summary>
public sealed class GrowthModule : IFullNetModule
{
    /// <inheritdoc/>
    public string Name => "Growth";

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Dependencies => ["Identity", "Tenancy", "Points"];

    /// <inheritdoc/>
    public IReadOnlyCollection<string> OptionalContractDependencies => ["Workflow"];

    /// <inheritdoc/>
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        AddStore(services);
        services.TryAddScoped<CheckinAccess>();
        services.TryAddScoped<MyRewardStore>();
        services.TryAddScoped<MyRewardHistory>();
        services.TryAddScoped<CheckinService>();
        services.TryAddScoped<AdvancedIncentives>();
        services.TryAddScoped<DailyTasks>();
        services.TryAddScoped<LoginEntry>();
        services.TryAddScoped<CampaignService>();
        services.TryAddScoped<Promoters>();
        services.TryAddScoped<ReferralLinks>();
        services.TryAddScoped<ReferralAttribution>();
        services.TryAddScoped<ReferralChannels>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IConfigureOptions<RateLimiterOptions>, ReferralPreviewRateLimit>());
        services.TryAddScoped<RewardSource>();
        services.TryAddScoped<RecoveryStore>();
        services.TryAddScoped<RewardRecovery>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IAuthorizationCatalogContributor, GrowthAuthorizationContributor>());
        services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, GrowthJsonContext.Default));
    }

    /// <inheritdoc/>
    public void AddBackgroundServices(IServiceCollection services, IConfiguration configuration)
    {
        AddStore(services);
        services.AddHostedService<ActivationWorker>();
        services.TryAddScoped<ReferralSourceRetention>();
        services.AddHostedService<ReferralMaintenanceWorker>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler, LoginEntryHandler>());
        services.TryAddScoped<RewardSource>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IWorkflowInstanceCompletedSink, WorkflowTaskSink>());
        services.TryAddScoped<IGrowthRewardSource>(sp => sp.GetRequiredService<RewardSource>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIntegrationEventHandler, GrowthReceiptHandler>());
    }

    private static void AddStore(IServiceCollection services)
    {
#if FULLNET_AOT_COMPILE
        new GrowthDapperAotMaterializerContributor().RegisterMaterializers(
            new global::Full.NET.Data.Dapper.DapperAotMaterializerRegistrar());
#endif
        services.TryAddScoped<PromoterStore>();
        services.TryAddScoped<ReferralCommitments>();
        services.TryAddScoped<ReferralObservations>();
        services.TryAddScoped<ReferralInstallments>();
        services.TryAddScoped<IReferralInstallmentSource>(sp => sp.GetRequiredService<ReferralInstallments>());
        services.TryAddScoped<ReferralCases>();
        services.TryAddScoped<IReferralAppealSource>(sp => sp.GetRequiredService<ReferralCases>());
        services.TryAddScoped<ReferralSettlementDispatch>();
        services.TryAddScoped<IReferralSettlementSource>(sp => sp.GetRequiredService<ReferralSettlementDispatch>());
        services.TryAddScoped<IReferralCommitmentSource>(sp => sp.GetRequiredService<ReferralCommitments>());
        services.TryAddScoped<GrowthSettlement>();
        services.TryAddScoped<IGrowthSettlement>(sp => sp.GetRequiredService<GrowthSettlement>());
        services.TryAddScoped<CheckinStore>();
        services.TryAddScoped<IncentiveStore>();
        services.TryAddScoped<IncentiveOptions>();
        services.TryAddScoped<DailyTaskRules>();
        services.TryAddScoped<DailyTaskStore>();
        services.TryAddScoped<DailySlotStore>();
        services.TryAddScoped<LoginEntryStore>();
        services.TryAddScoped<CampaignStore>();
        services.TryAddScoped<ActivationStore>();
        services.TryAddScoped<ActivationIdentities>();
        services.TryAddScoped<MergeCaseStore>();
        services.TryAddScoped<MergeCases>();
        services.TryAddScoped<LearningRewards>();
        services.TryAddScoped<ActivationRewards>();
        services.TryAddScoped<IActivationApproval>(sp => sp.GetRequiredService<ActivationRewards>());
        services.TryAddScoped<DailyTaskRecorder>();
    }

    /// <inheritdoc/>
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        Endpoint.Map(endpoints);
        IncentiveEndpoint.Map(endpoints);
        DailyTaskEndpoint.Map(endpoints);
        ActivationEndpoint.Map(endpoints);
        CampaignEndpoint.Map(endpoints);
        PromoterEndpoint.Map(endpoints);
        ReferralLinkEndpoint.Map(endpoints);
        ReferralAttributionEndpoint.Map(endpoints);
        ReferralChannelsEndpoint.Map(endpoints);
        ReferralObservationEndpoint.Map(endpoints);
        ReferralCaseEndpoint.Map(endpoints);
        RecoveryEndpoint.Map(endpoints);
        MyRewardEndpoint.Map(endpoints);
        MergeCaseEndpoint.Map(endpoints);
    }
}

internal sealed class GrowthAuthorizationContributor : IAuthorizationCatalogContributor
{
    internal const string Read = "growth.checkins.read";
    internal const string Create = "growth.checkins.create";
    internal const string Makeup = "growth.checkins.makeup";
    internal const string ProgressRead = "growth.progress.read_self";
    internal const string ContributionRead = "growth.contributions.read";
    internal const string ContributionSubmit = "growth.contributions.create";
    internal const string ContributionReview = "growth.contributions.review";
    internal const string ReadTasks = "growth.tasks.read";
    internal const string EnterProduct = "growth.tasks.enter_product";
    internal const string ConfirmLogin = "growth.tasks.confirm_login";
    internal const string ReadActivation = "growth.activation.read";
    internal const string CaseRead = "growth.merge_cases.read";
    internal const string CaseReview = "growth.merge_cases.review";
    internal const string RewardRead = "growth.rewards.read";
    internal const string RewardRecover = "growth.rewards.recover";
    internal const string CampaignRead = "growth.campaigns.read";
    internal const string CampaignCreate = "growth.campaigns.create";
    internal const string CampaignSimulate = "growth.campaigns.simulate";
    internal const string CampaignReview = "growth.campaigns.review";
    internal const string CampaignStop = "growth.campaigns.stop";
    internal const string CampaignArchive = "growth.campaigns.archive";
    internal const string PromoterMine = "growth.promoters.read_self";
    internal const string PromoterApply = "growth.promoters.apply";
    internal const string PromoterList = "growth.promoters.read";
    internal const string PromoterReview = "growth.promoters.review";
    internal const string ReferralMine = "growth.referrals.read_self";
    internal const string ReferralConfirm = "growth.referrals.confirm";
    internal const string ReferralBudgetRead = "growth.referral_budgets.read";
    internal const string ReferralChannelsRead = "growth.referral_channels.read";
    internal const string ReferralObservationRead = "growth.referral_observations.read";
    internal const string ReferralReviewRead = "growth.referral_reviews.read";
    internal const string ReferralReviewFlag = "growth.referral_reviews.flag";
    internal const string ReferralReviewDecide = "growth.referral_reviews.decide";
    internal const string ReferralAppealRead = "growth.referral_appeals.read";
    internal const string ReferralAppealCreate = "growth.referral_appeals.create";
    internal const string ReferralAppealDecide = "growth.referral_appeals.decide";
    internal const string ReferralRead = "growth.referral_links.read";
    internal const string ReferralWrite = "growth.referral_links.write";
    public AuthorizationModuleDefinition Module { get; } = new("growth", "用户增长", 156);
    public IReadOnlyCollection<PermissionDefinition> Permissions { get; } =
    [
        new(ReferralBudgetRead, "核查推广预算原单", AuthorizationScope.Tenant),
        new(ReferralChannelsRead, "查看产品推广渠道统计", AuthorizationScope.Tenant),
        new(ReferralObservationRead, "核查推广观察结果", AuthorizationScope.Tenant),
        new(ReferralReviewRead, "查看推广灰名单复核", AuthorizationScope.Tenant),
        new(ReferralReviewFlag, "登记推广灰名单复核", AuthorizationScope.Tenant),
        new(ReferralReviewDecide, "裁决推广灰名单复核", AuthorizationScope.Tenant),
        new(ReferralAppealRead, "查看推广积分申诉", AuthorizationScope.Tenant),
        new(ReferralAppealCreate, "提交本人推广积分申诉", AuthorizationScope.Tenant),
        new(ReferralAppealDecide, "裁决推广积分申诉", AuthorizationScope.Tenant),
        new(ReferralMine, "查看本人推广来源及归属", AuthorizationScope.Tenant),
        new(ReferralConfirm, "确认本人来源与推广归属", AuthorizationScope.Tenant),
        new(ReferralRead, "查看本人推广链接", AuthorizationScope.Tenant),
        new(ReferralWrite, "签发、轮换和撤销本人推广链接", AuthorizationScope.Tenant),
        new(PromoterMine, "查看本人推广申请", AuthorizationScope.Tenant),
        new(PromoterApply, "提交本人推广申请", AuthorizationScope.Tenant),
        new(PromoterList, "查看产品推广申请", AuthorizationScope.Tenant),
        new(PromoterReview, "复核与处置推广资格", AuthorizationScope.Tenant),
        new(CaseRead, "查看首次激活归并冲突工单", AuthorizationScope.Tenant),
        new(CaseReview, "复核首次激活归并冲突工单", AuthorizationScope.Tenant),
        new(RewardRead, "核查增长奖励原单", AuthorizationScope.Tenant),
        new(RewardRecover, "重投增长原件或同步积分回执", AuthorizationScope.Tenant),
        new(CampaignRead, "查看活动规则", AuthorizationScope.Tenant),
        new(CampaignCreate, "创建活动版本", AuthorizationScope.Tenant),
        new(CampaignSimulate, "试算活动成本", AuthorizationScope.Tenant),
        new(CampaignReview, "复核活动发布", AuthorizationScope.Tenant),
        new(CampaignStop, "停止活动新增", AuthorizationScope.Tenant),
        new(CampaignArchive, "归档活动版本", AuthorizationScope.Tenant),
        new(ReadActivation, "查看本人首次激活奖励", AuthorizationScope.Tenant),
        new(ReadTasks, "查看本人每日任务", AuthorizationScope.Tenant),
        new(EnterProduct, "进入产品后自动登记本人登录", AuthorizationScope.Tenant),
        new(ConfirmLogin, "确认本人交互登录", AuthorizationScope.Tenant),
        new(Read, "查看本人签到", AuthorizationScope.Tenant),
        new(Create, "本人签到", AuthorizationScope.Tenant),
        new(Makeup, "本人补签", AuthorizationScope.Tenant),
        new(ProgressRead, "查看本人成长和勋章", AuthorizationScope.Tenant),
        new(ContributionRead, "核对产品贡献", AuthorizationScope.Tenant),
        new(ContributionSubmit, "登记产品贡献原件", AuthorizationScope.Tenant),
        new(ContributionReview, "独立复核产品贡献", AuthorizationScope.Tenant),
    ];
    public IReadOnlyCollection<NavigationDefinition> Navigation => [];
    public IReadOnlyCollection<AuthorizationActionDefinition> Actions { get; } =
    [
        new(ReferralReviewRead, "points-programs", ReferralReviewRead, "查看推广灰名单复核", "referral-review-read", 140),
        new(ReferralReviewFlag, "points-programs", ReferralReviewFlag, "登记推广灰名单复核", "referral-review-flag", 150),
        new(ReferralReviewDecide, "points-programs", ReferralReviewDecide, "裁决推广灰名单复核", "referral-review-decide", 160),
        new(ReferralAppealRead, "points-programs", ReferralAppealRead, "查看推广积分申诉", "referral-appeal-read", 170),
        new(ReferralAppealDecide, "points-programs", ReferralAppealDecide, "裁决推广积分申诉", "referral-appeal-decide", 180),
        new(ContributionRead, "points-programs", ContributionRead, "核对产品贡献", "growth-contribution-read", 190),
        new(ContributionSubmit, "points-programs", ContributionSubmit, "登记产品贡献原件", "growth-contribution-create", 200),
        new(ContributionReview, "points-programs", ContributionReview, "独立复核产品贡献", "growth-contribution-review", 210),
    ];
}
