using System.Net;
using System.Text.Json;
using Full.NET.Modules.Workflow.Domain;
using Full.NET.Modules.Workflow.Execution.Connectors;

namespace Full.NET.UnitTests.Workflow;

/// <summary>连接器目录授权、DNS固定连接及副作用不确定结果必须独立于租约与网络重试。</summary>
[TestClass]
public sealed class WorkflowConnectorTransportTests
{
    private static WorkflowFormSchema Shape(string key, string kind) => new(1, 1, [new("main", [new(key, kind, true, new Dictionary<string, JsonElement>())])]);
    private static WorkflowHttpConnectorRegistration Registration(bool idempotent = true) => new("credit.check", 1,
        new Uri("https://connector.example.test/check"), new HashSet<string>(["host"], StringComparer.Ordinal),
        Shape("subject", "text"), Shape("score", "integer"), idempotent, 10, 3, "env:WORKFLOW_TEST_CONNECTOR_TOKEN");
    private static WorkflowBoundHttpConnector Bound(bool idempotent = true) => new WorkflowConnectorCatalog([Registration(idempotent)]).Find("host", "credit.check", 1)!;

    [TestMethod]
    public void Synchronous_listener_binding_is_ordered_tenant_scoped_and_does_not_rewrite_the_draft()
    {
        var catalog = new WorkflowConnectorCatalog([Registration()]);
        var schema = new WorkflowFormSchema(1, 1, [new("main", [new("title", "text", true, new Dictionary<string, JsonElement>()),
            new("count", "integer", false, new Dictionary<string, JsonElement>())])]);
        var listener = new { listenerKey = "first", actionKey = "connector.sync", eventKey = "continued", actionVersion = 1, enabled = true,
            connector = new { fieldPolicies = new { title = "readOnly", count = "editable" },
                connectorPolicy = new { connectorKey = "credit.check", connectorVersion = 1, inputFields = new { subject = "title" },
                    outputFields = new { count = "score" } } } };
        WorkflowDefinitionDraft Draft(object[] listeners, string title = "readOnly") => new(1, [
            new("copy", "notify.cc", 1, JsonSerializer.SerializeToElement(new { nextNodeKeys = new[] { "end" }, fieldPolicies = new { title }, listeners }))], "automation");
        var draft = Draft([listener, listener with { listenerKey = "paused", enabled = false }, listener with { listenerKey = "second" },
            new { listenerKey = "notice", actionKey = "notify.initiator", eventKey = "completed", actionVersion = 1 }]);
        Assert.IsTrue(catalog.TryBindDraft("host", draft, schema, out var bound));
        Assert.HasCount(1, draft.Nodes);
        Assert.HasCount(3, bound!.Nodes);
        var owner = bound.Nodes.Single(n => n.NodeKey == "copy");
        Assert.AreEqual(1, owner.Config.GetProperty("listeners").GetArrayLength());
        WorkflowNodeDraft Next(WorkflowNodeDraft node) => bound.Nodes.Single(item => item.NodeKey == node.Config.GetProperty("nextNodeKeys")[0].GetString());
        Assert.AreEqual("first", Next(owner).Config.GetProperty("nodeName").GetString());
        Assert.AreEqual("second", Next(Next(owner)).Config.GetProperty("nodeName").GetString());
        Assert.AreEqual("end", Next(Next(owner)).Config.GetProperty("nextNodeKeys")[0].GetString());
        Assert.IsTrue(Next(owner).Config.TryGetProperty("boundConnectorHash", out _));
        Assert.IsFalse(catalog.TryBindDraft("tenant:other", draft, schema, out _));
        Assert.IsFalse(catalog.TryBindDraft("host", Draft([listener], "hidden"), schema, out _));
        var protectedDraft = draft with { Nodes = [
            new("start", "start", 1, JsonSerializer.SerializeToElement(new { ccFieldDefaults = new { count = "readOnly" } })),
            .. draft.Nodes] };
        Assert.IsFalse(catalog.TryBindDraft("host", protectedDraft, schema, out _));
        Assert.IsFalse(catalog.TryBindDraft("host", Draft([listener, listener]), schema, out _));
        Assert.IsFalse(catalog.TryBindDraft("host", Draft([listener with { eventKey = "assigned" }]), schema, out _));
    }

    [TestMethod]
    public void Catalog_reserves_the_header_namespace_and_rejects_ambiguous_paths()
    {
        foreach (var name in new[] { "header.Authorization", "header.Cookie", "header.Idempotency-Key", "header.Host",
            "header.X-Forwarded-For", "Header.X-Workflow-Tag", "header.X-Workflow-" })
            Assert.ThrowsExactly<InvalidOperationException>(() => new WorkflowConnectorCatalog([
                Registration() with { RequestSchema = Shape(name, "text") }]));
        foreach (var name in new[] { "data..age", "data.constructor.age", "data.0", "a.b.c.d.e.f.g.h.i" })
            Assert.ThrowsExactly<InvalidOperationException>(() => new WorkflowConnectorCatalog([
                Registration() with { ResponseSchema = Shape(name, "integer") }]));
    }

    [TestMethod]
    public async Task Only_registered_headers_leave_the_snapshot_and_never_enter_the_body()
    {
        const string key = "header.X-Workflow-Tag";
        var bound = new WorkflowConnectorCatalog([Registration() with { RequestSchema = Shape(key, "text") }])
            .Find("host", "credit.check", 1)!;
        var sent = 0;
        var client = new WorkflowConnectorHttpClient(_ => new HttpClient(new Handler(async (request, token) =>
        {
            sent++;
            Assert.AreEqual("approved", request.Headers.GetValues("X-Workflow-Tag").Single());
            Assert.AreEqual("{}", await request.Content!.ReadAsStringAsync(token));
            Assert.AreEqual("token", request.Headers.Authorization!.Parameter);
            return new(HttpStatusCode.OK) { Content = new StringContent("""{"score":7}""") };
        })), _ => "token");
        foreach (var invalid in new[] { "a\r\nb", " x", "x ", "x\u007f", "中文", new string('x', 257) })
        {
            var input = JsonSerializer.Serialize(new Dictionary<string, string> { [key] = invalid });
            Assert.AreEqual("rejected", (await client.SendAsync(bound, Guid.CreateVersion7(), input, default)).OutcomeKey);
        }
        Assert.AreEqual("succeeded", (await client.SendAsync(bound, Guid.CreateVersion7(),
            """{"header.X-Workflow-Tag":"approved"}""", default)).OutcomeKey);
        Assert.AreEqual(1, sent);
    }

    [TestMethod]
    [DataRow("""{"meta":{"code":0},"data":{"allowed":true}}""", "succeeded", "go")]
    [DataRow("""{"meta":{"code":200},"data":{"allowed":false}}""", "succeeded", "stop")]
    [DataRow("""{"meta":{"code":409}}""", "rejected", null)]
    [DataRow("""{"data":{"allowed":true}}""", "failed", null)]
    [DataRow("""{"meta":{"code":0},"data":{"allowed":"false"}}""", "failed", null)]
    public async Task Remote_decision_requires_an_accepted_typed_response_before_branching(string json, string outcome, string? route)
    {
        var label = new WorkflowFormField("label", "text", true, new Dictionary<string, JsonElement>());
        var allowed = new WorkflowFormField("allowed", "switch", false, new Dictionary<string, JsonElement>());
        var schema = new WorkflowFormSchema(1, 1, [new("main", [label, allowed])]);
        var catalog = new WorkflowConnectorCatalog([Registration() with {
            RequestSchema = Shape("header.X-Workflow-Label", "text"),
            ResponseSchema = new(1, 1, [new("main", [new("meta.code", "integer", true, new Dictionary<string, JsonElement>()),
                allowed with { FieldKey = "data.allowed", Required = true }])])
        }]);
        var config = JsonSerializer.SerializeToElement(new { fieldPolicies = new { label = "readOnly", allowed = "editable" },
            connectorPolicy = new { connectorKey = "credit.check", connectorVersion = 1, timeoutSeconds = 3,
                inputFields = new Dictionary<string, string> { ["header.X-Workflow-Label"] = "label" },
                codePath = "meta.code", acceptedCodes = new[] { 0, 200 }, outputFields = new { allowed = "data.allowed" } } });
        var input = new Dictionary<string, JsonElement> { ["label"] = JsonSerializer.SerializeToElement("task") };
        Assert.IsTrue(WorkflowConnectorPolicy.TryRead(config, schema, out var policy));
        Assert.IsTrue(catalog.CanBind("host", policy!, out var bound));
        Assert.IsTrue(policy!.TryCreateInput(input, out var requestJson));
        var client = new WorkflowConnectorHttpClient(_ => new HttpClient(new Handler((request, _) =>
        {
            Assert.AreEqual("task", request.Headers.GetValues("X-Workflow-Label").Single());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        })), _ => "token");
        var response = await client.SendAsync(bound!, Guid.CreateVersion7(), requestJson!, default, policy);
        Assert.AreEqual(outcome, response.OutcomeKey);
        if (route is null)
        {
            Assert.IsNull(response.ResponseJson);
            Assert.IsFalse(WorkflowAsyncOutputPolicy.TryMap(policy, input, input, json, out _));
            return;
        }
        Assert.IsTrue(WorkflowAsyncOutputPolicy.TryMap(policy, input, input, response.ResponseJson!, out var output));
        var gateway = new WorkflowExclusiveGatewayDefinition([new("pass", "go",
            new("allowed", WorkflowExclusiveGatewayOperator.Equals, JsonSerializer.SerializeToElement(true), allowed))], "stop");
        Assert.IsTrue(gateway.TrySelectBranch(output!.Values, out var selected));
        Assert.AreEqual(route, selected.NextNodeKey);
    }

    [TestMethod]
    public void Timeouts_and_code_fields_must_match_the_registered_contract()
    {
        var catalog = new WorkflowConnectorCatalog([Registration()]);
        bool Binds(int timeout, string path, int[] codes)
        {
            var config = JsonSerializer.SerializeToElement(new { fieldPolicies = new { }, connectorPolicy = new {
                connectorKey = "credit.check", connectorVersion = 1, inputFields = new { }, outputFields = new { },
                inputConstants = new { subject = "ready" }, timeoutSeconds = timeout, codePath = path, acceptedCodes = codes } });
            return WorkflowConnectorPolicy.TryRead(config, Shape("title", "text"), out var policy) && catalog.CanBind("host", policy!, out _);
        }
        Assert.IsTrue(Binds(5, "score", [0, 200]));
        Assert.IsFalse(Binds(0, "score", [0]));
        Assert.IsFalse(Binds(11, "score", [0]));
        Assert.IsFalse(Binds(5, "code", [0]));
        Assert.IsFalse(Binds(5, "score", [0, 0]));
        Assert.IsFalse(Binds(5, "score", []));
    }

    [TestMethod]
    public void Constant_input_is_checked_against_the_pinned_request_contract()
    {
        var catalog = new WorkflowConnectorCatalog([Registration()]);
        bool Binds(object constants)
        {
            var config = JsonSerializer.SerializeToElement(new { fieldPolicies = new { }, connectorPolicy = new {
                connectorKey = "credit.check", connectorVersion = 1, inputFields = new { }, outputFields = new { }, inputConstants = constants } });
            Assert.IsTrue(WorkflowConnectorPolicy.TryRead(config, Shape("title", "text"), out var policy));
            Assert.IsFalse(catalog.CanBind("tenant:other", policy!, out _));
            return catalog.CanBind("host", policy!, out _);
        }
        Assert.IsTrue(Binds(new { subject = "fixed" }));
        Assert.IsFalse(Binds(new { subject = 1 }));
        Assert.IsFalse(Binds(new { other = "fixed" }));
        Assert.IsFalse(Binds(new { subject = "fixed", other = true }));
    }

    [TestMethod]
    public void Publish_binding_replaces_client_hash_and_checks_scope_and_parameter_types()
    {
        var catalog = new WorkflowConnectorCatalog([Registration()]);
        var schema = new WorkflowFormSchema(1, 1, [new("main", [new("title", "text", true, new Dictionary<string, JsonElement>()), new("count", "integer", false, new Dictionary<string, JsonElement>())])]);
        var config = JsonSerializer.SerializeToElement(new { boundConnectorHash = "untrusted-client-hash", fieldPolicies = new { title = "readOnly", count = "editable" },
            connectorPolicy = new { connectorKey = "credit.check", connectorVersion = 1, inputFields = new { subject = "title" }, outputFields = new { count = "score" } } });
        var draft = new WorkflowDefinitionDraft(1, [new("trigger", "integration.trigger", 1, config)], "automation");
        Assert.IsTrue(catalog.TryBindDraft("host", draft, schema, out var bound));
        Assert.AreEqual(catalog.Find("host", "credit.check", 1)!.ContentHash, bound!.Nodes[0].Config.GetProperty("boundConnectorHash").GetString());
        Assert.AreEqual("untrusted-client-hash", draft.Nodes[0].Config.GetProperty("boundConnectorHash").GetString());
        Assert.IsFalse(catalog.TryBindDraft("tenant:0191234567897abc8def0123456789ab", draft, schema, out _));
        var retired = new WorkflowConnectorCatalog([Registration() with { AllowNewBindings = false }]);
        Assert.IsFalse(retired.TryBindDraft("host", draft, schema, out _));
        Assert.IsFalse(retired.ForScope("host").Single().Definition.AllowNewBindings);
        Assert.IsNotNull(retired.Find("host", "credit.check", 1, catalog.Find("host", "credit.check", 1)!.ContentHash));
        Assert.IsTrue(WorkflowConnectorPolicy.TryRead(config, schema, out var policy));
        Assert.IsTrue(retired.CanBind("host", policy!, out _));
        var wrong = new WorkflowConnectorCatalog([Registration() with { RequestSchema = Shape("subject", "integer") }]);
        Assert.IsFalse(wrong.TryBindDraft("host", draft, schema, out _));
    }

    [TestMethod]
    public void Malformed_legacy_drafts_are_left_for_graph_compilation_without_dereferencing_them()
    {
        var catalog = new WorkflowConnectorCatalog([]); var draft = new WorkflowDefinitionDraft(1, null!);
        Assert.IsTrue(catalog.TryBindDraft("host", draft, Shape("subject", "text"), out var bound)); Assert.AreSame(draft, bound);
        Assert.IsFalse(WorkflowDefinitionCompiler.Compile(bound!).IsSuccess);
    }

    [TestMethod]
    public void Catalog_freezes_scope_and_configuration_and_never_falls_back_to_another_version()
    {
        var scope = new HashSet<string>(["host"], StringComparer.Ordinal);
        var registration = Registration() with { AllowedScopes = scope };
        var catalog = new WorkflowConnectorCatalog([registration]); var value = catalog.Find("host", "credit.check", 1)!;
        scope.Add("tenant:0191234567897abc8def0123456789ab");
        Assert.IsNull(catalog.Find("tenant:0191234567897abc8def0123456789ab", "credit.check", 1));
        Assert.IsNull(catalog.Find("host", "credit.check", 2)); Assert.IsNull(catalog.Find("host", "credit.check", 1, "wrong"));
        Assert.AreSame(value, catalog.Find("host", "credit.check", 1, value.ContentHash));
        var changed = new WorkflowConnectorCatalog([registration with { Target = new Uri("https://connector.example.test/changed") }]);
        Assert.AreNotEqual(value.ContentHash, changed.Find("host", "credit.check", 1)!.ContentHash);
        Assert.ThrowsExactly<InvalidOperationException>(() => new WorkflowConnectorCatalog([registration, registration]));
    }

    [TestMethod]
    [DataRow("https://localhost/check")]
    [DataRow("https://localhost./check")]
    [DataRow("https://service.local/check")]
    [DataRow("https://metadata.google.internal/check")]
    [DataRow("https://127.0.0.1/check")]
    [DataRow("https://10.0.0.1/check")]
    [DataRow("https://169.254.169.254/check")]
    [DataRow("https://168.63.129.16/check")]
    [DataRow("https://[::ffff:192.168.1.1]/check")]
    [DataRow("https://[fd00::1]/check")]
    [DataRow("https://user:password@example.test/check")]
    [DataRow("http://example.test/check")]
    [DataRow("https://example.test/check#fragment")]
    public void Non_public_or_credential_bearing_targets_are_rejected(string url)
    {
        Assert.IsFalse(WorkflowConnectorNetwork.AllowsTarget(new Uri(url)));
        Assert.ThrowsExactly<InvalidOperationException>(() => new WorkflowConnectorCatalog([Registration() with { Target = new Uri(url) }]));
    }

    [TestMethod]
    public async Task Mixed_dns_answers_are_rejected_before_any_socket_is_opened()
    {
        var opened = 0;
        var network = new WorkflowConnectorNetwork((_, _) => Task.FromResult(new[] { IPAddress.Parse("93.184.216.34"), IPAddress.Parse("10.0.0.1") }),
            (_, _) => { opened++; return ValueTask.FromResult<Stream>(new MemoryStream()); });
        await Assert.ThrowsExactlyAsync<WorkflowConnectorDestinationException>(() => network.ConnectAsync(new Uri("https://example.test/"), new("example.test", 443), default).AsTask());
        Assert.AreEqual(0, opened);
    }

    [TestMethod]
    public async Task Socket_connects_the_exact_validated_ip_and_rejects_target_substitution()
    {
        IPEndPoint? opened = null;
        var network = new WorkflowConnectorNetwork((_, _) => Task.FromResult(new[] { IPAddress.Parse("93.184.216.34") }),
            (endpoint, _) => { opened = endpoint; return ValueTask.FromResult<Stream>(new MemoryStream()); });
        await using var stream = await network.ConnectAsync(new Uri("https://example.test/"), new("example.test", 443), default);
        Assert.AreEqual("93.184.216.34", opened!.Address.ToString());
        await Assert.ThrowsExactlyAsync<WorkflowConnectorDestinationException>(() => network.ConnectAsync(new Uri("https://example.test/"), new("other.test", 443), default).AsTask());
    }

    [TestMethod]
    [DataRow(400, false, "rejected")]
    [DataRow(401, true, "rejected")]
    [DataRow(500, false, "outcome_unknown")]
    [DataRow(500, true, "retryable")]
    [DataRow(429, false, "outcome_unknown")]
    [DataRow(302, true, "outcome_unknown")]
    [DataRow(200, true, "succeeded")]
    public async Task Remote_status_and_idempotency_capability_determine_safe_outcome(int status, bool idempotent, string expected)
    {
        var client = new WorkflowConnectorHttpClient(_ => new HttpClient(new Handler((_, _) => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent("{\"score\":7}") }))), _ => "test-token");
        var result = await client.SendAsync(Bound(idempotent), Guid.CreateVersion7(), "{\"subject\":\"Example\"}", default);
        Assert.AreEqual(expected, result.OutcomeKey);
    }

    [TestMethod]
    [DataRow(false, "outcome_unknown")]
    [DataRow(true, "retryable")]
    public async Task Timeout_does_not_claim_the_remote_side_effect_was_rolled_back(bool idempotent, string expected)
    {
        var client = new WorkflowConnectorHttpClient(_ => new HttpClient(new Handler((_, _) => throw new TaskCanceledException("remote result unavailable"))), _ => "test-token");
        Assert.AreEqual(expected, (await client.SendAsync(Bound(idempotent), Guid.CreateVersion7(), "{\"subject\":\"Example\"}", default)).OutcomeKey);
    }

    [TestMethod]
    public async Task Stable_activation_key_and_secret_reference_are_kept_out_of_request_body_and_results()
    {
        var keys = new List<string>(); var activation = Guid.CreateVersion7();
        var client = new WorkflowConnectorHttpClient(_ => new HttpClient(new Handler(async (request, token) => {
            keys.Add(request.Headers.GetValues("Idempotency-Key").Single()); Assert.AreEqual("test-token", request.Headers.Authorization!.Parameter);
            Assert.AreEqual("{\"subject\":\"Example\"}", await request.Content!.ReadAsStringAsync(token));
            return new(HttpStatusCode.OK) { Content = new StringContent("{\"score\":7}") };
        })), reference => reference == "env:WORKFLOW_TEST_CONNECTOR_TOKEN" ? "test-token" : null);
        var first = await client.SendAsync(Bound(), activation, "{\"subject\":\"Example\"}", default);
        var second = await client.SendAsync(Bound(), activation, "{\"subject\":\"Example\"}", default);
        CollectionAssert.AreEqual(new[] { activation.ToString("D"), activation.ToString("D") }, keys.ToArray());
        Assert.AreEqual(first, second); Assert.AreEqual("{\"score\":7}", first.ResponseJson);
    }

    [TestMethod]
    public async Task Invalid_input_secret_or_response_never_becomes_a_retryable_business_success()
    {
        var sent = 0;
        var client = new WorkflowConnectorHttpClient(_ => new HttpClient(new Handler((_, _) => { sent++; return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"score\":\"wrong type\"}") }); })), _ => "test-token");
        Assert.AreEqual("rejected", (await client.SendAsync(Bound(), Guid.CreateVersion7(), "{\"subject\":1}", default)).OutcomeKey); Assert.AreEqual(0, sent);
        Assert.AreEqual("failed", (await client.SendAsync(Bound(), Guid.CreateVersion7(), "{\"subject\":\"Example\"}", default)).OutcomeKey); Assert.AreEqual(1, sent);
        var missing = new WorkflowConnectorHttpClient(_ => throw new InvalidOperationException("must not send"), _ => null);
        Assert.AreEqual("rejected", (await missing.SendAsync(Bound(), Guid.CreateVersion7(), "{\"subject\":\"Example\"}", default)).OutcomeKey);
    }

    [TestMethod]
    [DataRow(false, "failed", "workflow.connector.response_invalid")]
    [DataRow(true, "outcome_unknown", "workflow.connector.result_unconfirmed")]
    public async Task Response_body_failure_retains_the_received_status(bool interrupted, string expected, string error)
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = interrupted ? new StreamContent(new InterruptedBody()) : new ByteArrayContent([0xff])
        };
        var client = new WorkflowConnectorHttpClient(
            _ => new HttpClient(new Handler((_, _) => Task.FromResult(response))), _ => "test-token");
        var result = await client.SendAsync(Bound(idempotent: false), Guid.CreateVersion7(),
            """{"subject":"Example"}""", default);

        Assert.AreEqual(expected, result.OutcomeKey);
        Assert.AreEqual(200, result.HttpStatusCode);
        Assert.AreEqual(error, result.ErrorKey);
        Assert.IsNull(result.ResponseJson);
    }

    private sealed class InterruptedBody : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(new IOException("Response body was interrupted."));
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken); }
}
