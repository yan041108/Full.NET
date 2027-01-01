using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Composition;
using Full.NET.Modules.EnterpriseRequest;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Workflow.Contracts;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Full.NET.Host.Worker;

/// <summary>独立测试进程的静态应用目录；故障挂起仅存在于此测试项目。</summary>
internal static class ApplicationWorkerModuleCatalog
{
    internal static void Register(IServiceCollection services, IConfiguration configuration)
    {
        var existing = services.Where(d => d.ServiceType == typeof(IHostedService)).ToHashSet();
        services.AddFullNetApplicationModules(configuration, FullNetHostProfile.Worker, [new EnterpriseRequestModule()]);
        if (WorkflowConnectorRecoveryFixture.TryRegister(services, configuration, existing)) return;
        if (NotificationSmtpRecoveryFixture.TryRegister(services, configuration, existing)) return;
        if (AdmissionPressureFixture.TryRegister(services, configuration, existing)) return;
        if (JobsLeaseRecoveryFixture.TryRegister(services, configuration, existing)) return;
        if (ReportingRecoveryFixture.TryRegister(services, configuration, existing)) return;
        if (ImportCheckpointRecoveryFixture.TryRegister(services, configuration, existing)) return;
        if (OfficePreviewRecoveryFixture.TryRegister(services, configuration, existing)) return;
        var receiver=configuration["RecoveryFixture:WebhookReceiverUrl"];
        var withWebhooks=!string.IsNullOrWhiteSpace(receiver);
        var mode = configuration["RecoveryFixture:Pause"] ?? "none";
        var withSeats = mode is "seat-confirm" or "seat-recovery";
        // 只保留本次业务恢复直接使用的模块循环；官方入口随后照常注册生产 Outbox。
        foreach (var descriptor in services.Where(d => d.ServiceType == typeof(IHostedService) && !existing.Contains(d)
            && d.ImplementationType?.Name is not ("WorkflowRecoveryHostedProcessor" or "NotificationDeliveryHostedProcessor")
            && !(withSeats && d.ImplementationType?.Name == "TenantSeatRecoveryWorker")
            && !(withWebhooks&&d.ImplementationType?.Name=="WebhookDeliveryHostedProcessor")).ToArray()) services.Remove(descriptor);
        if(withWebhooks)
        {
            if(!Uri.TryCreate(receiver,UriKind.Absolute,out var target)||target.Scheme!="http"||target.Host!="127.0.0.1"||target.AbsolutePath!="/webhooks"||target.Query.Length!=0||target.Fragment.Length!=0)
                throw new InvalidOperationException("本测试只允许明确的回环接收端。");
            // 仅替换命名 HTTP 传输路由；生产 Worker 的目标校验、签名、队列、事务和落账保持不变。
            services.AddHttpClient("FullNet.Webhooks.Delivery").ConfigurePrimaryHttpMessageHandler(()=>new ReceiverForwarder(target));
            if(bool.TryParse(configuration["RecoveryFixture:WebhookFailAfterEnqueueOnce"],out var failOnce)&&failOnce)
            {
                var original=services.Single(d=>d.ServiceType==typeof(IWorkflowInstanceCompletedSink)&&d.ImplementationType?.Name=="WorkflowInstanceCompletedWebhookSink");
                var state=new EnqueueAcknowledgementFault(configuration["RecoveryFixture:GateFile"]??throw new InvalidOperationException("缺少验收故障标记。"));
                services.Remove(original);services.Add(ServiceDescriptor.Describe(typeof(IWorkflowInstanceCompletedSink),sp=>new WebhookAcknowledgementGate(
                    (IWorkflowInstanceCompletedSink)ActivatorUtilities.CreateInstance(sp,original.ImplementationType!),state),original.Lifetime));
            }
        }
        if (mode is "none" or "seat-recovery") return;
        var file = configuration["RecoveryFixture:GateFile"] ?? throw new InvalidOperationException("缺少本测试拥有的故障检查点文件。");
        if (mode == "seat-confirm")
        {
            var original = services.Single(d => d.ServiceType == typeof(ITenantMemberSeatQuotaPort));
            services.Remove(original);
            services.Add(ServiceDescriptor.Describe(typeof(ITenantMemberSeatQuotaPort), sp =>
                new SeatConfirmationGate((ITenantMemberSeatQuotaPort)ActivatorUtilities.CreateInstance(sp, original.ImplementationType!), file), original.Lifetime));
        }
        else if (mode == "submission")
        {
            var original = services.Single(d => d.ServiceType == typeof(IIntegrationEventHandler) && d.ImplementationType?.Name == "EnterpriseRequestApprovalSubmittedHandler");
            services.Remove(original);
            services.Add(ServiceDescriptor.Describe(typeof(IIntegrationEventHandler), sp =>
                new SubmittedGate((IIntegrationEventHandler)ActivatorUtilities.CreateInstance(sp, original.ImplementationType!), file), original.Lifetime));
        }
        else if (mode == "outcome")
        {
            var original = services.Single(d => d.ServiceType == typeof(IWorkflowInstanceCompletedSink) && d.ImplementationType?.Name == "WorkflowInstanceCompletedEnterpriseRequestSink");
            services.Remove(original);
            services.Add(ServiceDescriptor.Describe(typeof(IWorkflowInstanceCompletedSink), sp =>
                new OutcomeGate((IWorkflowInstanceCompletedSink)ActivatorUtilities.CreateInstance(sp, original.ImplementationType!), file), original.Lifetime));
        }
        else throw new InvalidOperationException("不支持的恢复测试挂起点。");
    }

    private sealed class SeatConfirmationGate(ITenantMemberSeatQuotaPort original, string file) : ITenantMemberSeatQuotaPort
    {
        public Task<Result<bool>> TryReserveAsync(Guid tenantId, string operationId, CancellationToken cancellationToken = default) =>
            original.TryReserveAsync(tenantId, operationId, cancellationToken);
        public Task<Result<bool>> ReleaseAsync(Guid tenantId, string operationId, CancellationToken cancellationToken = default) =>
            original.ReleaseAsync(tenantId, operationId, cancellationToken);
        public Task<Result<bool>> CancelConsumptionAsync(Guid tenantId, string operationId, CancellationToken cancellationToken = default) =>
            original.CancelConsumptionAsync(tenantId, operationId, cancellationToken);
        public async Task<Result<bool>> ConfirmAsync(Guid tenantId, string operationId, CancellationToken cancellationToken = default)
        {
            var result = await original.ConfirmAsync(tenantId, operationId, cancellationToken);
            if (result.IsSuccess && result.Value)
            {
                // 配额确认已提交而 Identity 阶段尚未推进，父进程在此终止本测试 Worker。
                await File.WriteAllTextAsync(file + ".tmp", operationId, cancellationToken);
                File.Move(file + ".tmp", file);
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            return result;
        }
    }

    private sealed class ReceiverForwarder(Uri receiver):DelegatingHandler(new SocketsHttpHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false})
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {request.RequestUri=receiver;return base.SendAsync(request,token);}
    }

    private sealed class EnqueueAcknowledgementFault(string marker)
    {private int pending=1;internal bool Claim()=>Interlocked.Exchange(ref pending,0)==1;internal string Marker=>marker;}
    private sealed class WebhookAcknowledgementGate(IWorkflowInstanceCompletedSink original,EnqueueAcknowledgementFault fault):IWorkflowInstanceCompletedSink
    {
        public async Task HandleAsync(IntegrationEventContext context,WorkflowInstanceCompletedIntegrationEvent value,CancellationToken token)
        {
            await original.HandleAsync(context,value,token);
            if(!fault.Claim())return;
            await File.WriteAllTextAsync(fault.Marker+".tmp",context.MessageId.ToString("D"),token);File.Move(fault.Marker+".tmp",fault.Marker);
            throw new InvalidOperationException("test.webhook_enqueue_acknowledgement_lost");
        }
    }

    private static async Task PauseAsync(string file, Guid messageId, CancellationToken cancellationToken)
    {
        // 完成写入后再原子显示标记，父进程不会把部分写盘当成已越过提交边界。
        await File.WriteAllTextAsync(file + ".tmp", messageId.ToString("D"), cancellationToken);
        File.Move(file + ".tmp", file);
        await Task.Delay(Timeout.Infinite, cancellationToken);
    }

    private sealed class SubmittedGate(IIntegrationEventHandler original, string file) : IIntegrationEventHandler
    {
        public string EventType => original.EventType;
        public IReadOnlyList<string> LegacyEventTypes => original.LegacyEventTypes;
        public int SchemaVersion => original.SchemaVersion;
        public IntegrationEventIdempotencyStrategy IdempotencyStrategy => original.IdempotencyStrategy;
        public async Task HandleAsync(IntegrationEventContext context, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
        {
            await original.HandleAsync(context, payload, cancellationToken);
            await PauseAsync(file, context.MessageId, cancellationToken);
        }
        public Task HandleAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) => throw new NotSupportedException("恢复场景必须携带真实消息上下文。");
    }

    private sealed class OutcomeGate(IWorkflowInstanceCompletedSink original, string file) : IWorkflowInstanceCompletedSink
    {
        public async Task HandleAsync(IntegrationEventContext context, WorkflowInstanceCompletedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            await original.HandleAsync(context, integrationEvent, cancellationToken);
            await PauseAsync(file, context.MessageId, cancellationToken);
        }
    }
}
