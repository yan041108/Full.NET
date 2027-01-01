namespace Full.NET.Modules.Notifications.Contracts;

/// <summary>可选的 Host 任务失败提醒端口。仅在任务终态事务内调用，不接收异常、配置或用户输入的收件人。</summary>
public interface IJobFailureNotificationPublisher
{
    /// <summary>为已落账的失败执行写入通知请求，由通知模块独立投递。</summary>
    Task EnqueueAsync(Guid executionId, CancellationToken cancellationToken);
}
