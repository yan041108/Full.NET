using System.Net;
using System.Text.Json;
using Full.NET.Modules.Notifications.Providers.DingTalk;

namespace Full.NET.UnitTests.Notifications;

/// <summary>钉钉审批对账关联值由创建表单写入，并从审批详情中的唯一同名字段取回。</summary>
[TestClass]
public sealed class DingTalkApprovalCorrelationTransportTests
{
    [TestMethod]
    public async Task Approval_details_return_only_a_unique_correlation_field()
    {
        const string fieldName = "关联编号";
        var handler = new ApprovalProtocol();
        using var factory = new FixtureClientFactory(handler);
        var transport = new HttpDingTalkTransport(factory);

        var created = await transport.CreateProcessInstanceAsync("fixture-token",
            new DingTalkCreateProcessInstanceCommand("owner", "process", 1, 2, "title", null, "request",
                fieldName, "mirror-record"), default);
        Assert.AreEqual("remote-instance", created);
        using var payload = JsonDocument.Parse(handler.Payload!);
        var fields = payload.RootElement.GetProperty("formComponentValues").EnumerateArray();
        var correlation = fields.Single(field => field.GetProperty("name").GetString() == fieldName);
        Assert.AreEqual("mirror-record", correlation.GetProperty("value").GetString());

        var details = await transport.GetProcessInstanceAsync("fixture-token", created, default, fieldName);
        Assert.AreEqual("owner", details.OriginatorUserId);
        Assert.AreEqual("mirror-record", details.CorrelationValue);

        handler.DuplicateField = true;
        details = await transport.GetProcessInstanceAsync("fixture-token", created, default, fieldName);
        Assert.IsNull(details.CorrelationValue);
    }

    private sealed class FixtureClientFactory(ApprovalProtocol handler) : IHttpClientFactory, IDisposable
    {
        private readonly HttpClient client = new(handler);
        public HttpClient CreateClient(string name) => client;
        public void Dispose() => client.Dispose();
    }

    private sealed class ApprovalProtocol : HttpMessageHandler
    {
        internal string? Payload { get; private set; }
        internal bool DuplicateField { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.AreEqual("/v1.0/workflow/processInstances", request.RequestUri!.AbsolutePath);
            if (request.Method == HttpMethod.Post)
            {
                Payload = await request.Content!.ReadAsStringAsync(token);
                return new(HttpStatusCode.OK) { Content = new StringContent("""{"instanceId":"remote-instance"}""") };
            }

            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.AreEqual("?processInstanceId=remote-instance", request.RequestUri.Query);
            var body = DuplicateField
                ? """{"result":{"status":"RUNNING","originatorUserId":"owner","formComponentValues":[{"name":"关联编号","value":"mirror-record"},{"name":"关联编号","value":"other"}]}}"""
                : """{"result":{"status":"RUNNING","originatorUserId":"owner","formComponentValues":[{"name":"关联编号","value":"mirror-record"}]}}""";
            return new(HttpStatusCode.OK) { Content = new StringContent(body) };
        }
    }
}
