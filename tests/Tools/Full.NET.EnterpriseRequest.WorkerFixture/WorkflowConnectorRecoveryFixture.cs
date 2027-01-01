using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Full.NET.Host.Worker;

/// <summary>在独立 Worker 内记录测试外部请求，并控制回执是否能进入持久状态。</summary>
internal static class WorkflowConnectorRecoveryFixture
{
    internal static bool TryRegister(IServiceCollection services, IConfiguration configuration, HashSet<ServiceDescriptor> existing)
    {
        var mode = configuration["RecoveryFixture:Pause"];
        if (mode is not ("connector-source" or "connector-recovery")) return false;

        var directory = configuration["RecoveryFixture:ConnectorRequestDirectory"]
            ?? throw new InvalidOperationException("缺少连接器请求记录目录。");
        var recover = mode == "connector-recovery";
        var deduplicate = configuration.GetValue<bool>("RecoveryFixture:ConnectorDeduplicateRequests");
        // 源进程只领取活动和外调。接管进程同时启动生产屏障循环，以检验已保存结果能否继续执行。
        foreach (var descriptor in services.Where(item => item.ServiceType == typeof(IHostedService)
            && !existing.Contains(item)
            && item.ImplementationType?.Name is not ("WorkflowRecoveryHostedProcessor" or "WorkflowConnectorHostedProcessor")
            && !(recover && item.ImplementationType?.Name == "WorkflowAsyncBarrierHostedProcessor")).ToArray())
        {
            services.Remove(descriptor);
        }

        // 测试程序集在命名 HTTP 客户端处提供替身。这里不会建立网络连接。
        services.AddHttpClient("fullnet.workflow.connector")
            .ConfigurePrimaryHttpMessageHandler(() => new ControlledConnectorHandler(directory, recover, deduplicate));
        return true;
    }

    private sealed record Receipt(string Body, string Response);

    private sealed class ControlledConnectorHandler(string directory, bool recover, bool deduplicate) : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<Guid, byte> interruptedCalls = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var body = await request.Content!.ReadAsStringAsync(token);
            using var payload = JsonDocument.Parse(body);
            var subject = payload.RootElement.GetProperty("subject").GetString();
            var file = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".request");
            var idempotencyKey = Guid.ParseExact(request.Headers.GetValues("Idempotency-Key").Single(), "D");
            var status = subject is "retry-503" or "retry-crash" ? HttpStatusCode.ServiceUnavailable
                : recover ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
            var response = recover ? """{"score":99}""" : """{"score":7}""";
            var replayed = false;
            if (deduplicate)
            {
                // 用按键独占创建的回执模拟接收方落账。新键会产生新回执，旧键只读取首次结果。
                var receiptPath = Path.Combine(directory, idempotencyKey.ToString("N") + ".receipt");
                var candidatePath = file + ".receipt.tmp";
                await File.WriteAllTextAsync(candidatePath, JsonSerializer.Serialize(new Receipt(body, response)), token);
                try
                {
                    File.Move(candidatePath, receiptPath);
                }
                catch (IOException) when (File.Exists(receiptPath))
                {
                    File.Delete(candidatePath);
                    replayed = true;
                }

                var receipt = JsonSerializer.Deserialize<Receipt>(await File.ReadAllTextAsync(receiptPath, token))!;
                status = receipt.Body == body ? HttpStatusCode.OK : HttpStatusCode.Conflict;
                response = receipt.Response;
            }

            var observation = JsonSerializer.Serialize(new
            {
                workerPid = Environment.ProcessId,
                subject,
                idempotencyKey,
                body,
                replayed,
                method = request.Method.Method,
            });

            // 完整写入后才公开检查点，此后等待回执的源进程可以被父测试强制结束。
            await File.WriteAllTextAsync(file + ".tmp", observation, token);
            File.Move(file + ".tmp", file);
            // 第二次外调停在响应之前，使最后一代租约可由另一进程回收。
            var pauseFinalAttempt = subject == "retry-crash" && !interruptedCalls.TryAdd(idempotencyKey, 0);
            if (pauseFinalAttempt || !recover && subject == "without-response")
                await Task.Delay(Timeout.Infinite, token);

            return new HttpResponseMessage(status)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json"),
            };
        }
    }
}
