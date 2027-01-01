using System.Text.Json;
using Full.NET.Modules.Workflow.Domain;

namespace Full.NET.UnitTests.Workflow;

/// <summary>外部活动只映射授权字段，不接受连接配置、脚本路径或无类型的回填。</summary>
[TestClass]
public sealed class WorkflowConnectorPolicyTests
{
    private static readonly WorkflowFormSchema Schema = new(1, 1, [new("main", [
        new("title", "text", true, new Dictionary<string, JsonElement>()),
        new("count", "integer", false, new Dictionary<string, JsonElement>()),
        new("private", "text", false, new Dictionary<string, JsonElement>())])]);
    private const string Valid = """{"fieldPolicies":{"title":"readOnly","count":"editable"},"connectorPolicy":{"connectorKey":"credit.check","connectorVersion":2,"inputFields":{"subject":"title"},"outputFields":{"count":"score"}}}""";

    [TestMethod]
    public void Code_routes_are_real_forward_edges_and_cannot_bypass_mandatory_approval()
    {
        WorkflowNodeDraft Node(string key, string type, object config) => new(key, type, 1, JsonSerializer.SerializeToElement(config));
        WorkflowDefinitionDraft Flow(string target, int code = 409, string type = "integration.trigger") => new(1, [
            Node("start", "start", new { nextNodeKeys = new[] { "call" } }),
            Node("call", type, new { nextNodeKeys = new[] { "skip" }, fieldPolicies = new { },
                connectorPolicy = new { connectorKey = "credit.check", connectorVersion = 1, inputFields = new { }, outputFields = new { },
                    codePath = "code", acceptedCodes = new[] { 0 }, routeCodes = new[] { new { code, nextNodeKey = target } } } }),
            Node("skip", "control.empty", new { nextNodeKeys = new[] { "review" } }),
            Node("review", "human.approval", new { nextNodeKeys = new[] { "end" },
                assigneePolicy = new { sources = new[] { new { resolverKindKey = "specified_users", userIds = new[] { Guid.CreateVersion7() } } } } }),
            Node("end", "end", new { })], "approval");
        Assert.IsTrue(WorkflowDefinitionCompiler.Compile(Flow("review")).IsSuccess);
        foreach (var key in new[] { "end", "skip", "start", "call", "missing" })
            Assert.IsFalse(WorkflowDefinitionCompiler.Compile(Flow(key)).IsSuccess, key);
        Assert.IsFalse(WorkflowDefinitionCompiler.Compile(Flow("review", 0)).IsSuccess);
        Assert.IsFalse(WorkflowDefinitionCompiler.Compile(Flow("review", type: "integration.async_trigger")).IsSuccess);
    }

    [TestMethod]
    public void Default_action_only_applies_to_unmatched_integer_codes_and_obeys_explicit_rejections()
    {
        bool Read(string rule, out WorkflowConnectorPolicy? policy) => WorkflowConnectorPolicy.TryRead(Json(
            Valid.Replace("\"inputFields\"", "\"codePath\":\"code\",\"acceptedCodes\":[0],\"rejectedCodes\":[403],\"defaultCodeAction\":" +
                rule + ",\"inputFields\"", StringComparison.Ordinal)), Schema, out policy);
        foreach (var (rule, expected) in new[]
        {
            ("""{"action":"ignore"}""", WorkflowResponseAction.Ignore),
            ("""{"action":"terminate"}""", WorkflowResponseAction.Terminate),
            ("""{"action":"route","nextNodeKey":"finish"}""", WorkflowResponseAction.Route)
        })
        {
            Assert.IsTrue(Read(rule, out var policy));
            Assert.AreEqual(WorkflowResponseAction.Apply, policy!.ResponseAction(Json("""{"code":0}""")));
            Assert.AreEqual(WorkflowResponseAction.Reject, policy.ResponseAction(Json("""{"code":403}""")));
            Assert.AreEqual(WorkflowResponseAction.Invalid, policy.ResponseAction(Json("""{"code":"409"}""")));
            Assert.AreEqual(WorkflowResponseAction.Invalid, policy.ResponseAction(Json("{}")));
            Assert.AreEqual(expected, policy.ResponseAction(Json("""{"code":409}""")));
        }
        foreach (var rule in new[] { "null", "{}", """{"action":"apply"}""", """{"action":"route"}""",
            """{"action":"ignore","nextNodeKey":"end"}""", """{"action":"route","nextNodeKey":"bad key"}""" })
            Assert.IsFalse(Read(rule, out _));
    }

    [TestMethod]
    public void Input_projection_is_bounded_and_does_not_send_unmapped_fields()
    {
        Assert.IsTrue(WorkflowConnectorPolicy.TryRead(Json(Valid), Schema, out var policy));
        var input = Values("""{"title":"Example","private":"do not send"}""");
        Assert.IsTrue(policy!.TryCreateInput(input, out var body)); Assert.AreEqual("""{"subject":"Example"}""", body);
        Assert.IsFalse(policy.TryCreateInput(Values("""{"private":"only"}"""), out _));
    }

    [TestMethod]
    public void Fixed_values_and_fields_share_a_single_ordered_request_and_budget()
    {
        bool Read(string json, out WorkflowConnectorPolicy? policy) =>
            WorkflowConnectorPolicy.TryRead(Json(Valid.Replace("\"inputFields\"", "\"inputConstants\":" + json + ",\"inputFields\"", StringComparison.Ordinal)), Schema, out policy);
        Assert.IsTrue(Read("""{"z":false,"amount":"9.50","n":0}""", out var mixed));
        Assert.IsTrue(mixed!.TryCreateInput(Values("""{"title":"T","private":"secret"}"""), out var body));
        Assert.AreEqual("""{"amount":"9.50","n":0,"subject":"T","z":false}""", body);
        foreach (var input in new[] { """{"subject":"conflict"}""", """{"key":null}""", """{"key":[]}""",
            """{"key":1.5}""", """{"key":9007199254740992}""", """{"key":0,"key":1}""", """{"key":{}}""",
            JsonSerializer.Serialize(new { key = new string('a', 1025) }),
            JsonSerializer.Serialize(Enumerable.Range(0, 16).ToDictionary(n => $"k{n}", n => n)) })
            Assert.IsFalse(Read(input, out _), input);
    }

    [TestMethod]
    public void Ignored_codes_only_project_the_registered_code_and_never_overwrite_business_data()
    {
        var configured = Valid.Replace("\"inputFields\"", "\"codePath\":\"meta.code\",\"acceptedCodes\":[0],\"ignoredCodes\":[409],\"inputFields\"", StringComparison.Ordinal);
        Assert.IsTrue(WorkflowConnectorPolicy.TryRead(Json(configured), Schema, out var policy));
        var values = Values("""{"title":"Example","count":1}""");
        const string ignored = """{"meta":{"code":409},"score":99}""";
        Assert.IsTrue(policy!.TryMapOutput(values, ignored, out var unchanged));
        Assert.IsFalse(unchanged!.Matched);
        Assert.AreEqual(1, unchanged.Values["count"].GetInt32());
        Assert.IsTrue(WorkflowConnectorPolicy.TryRead(Json(configured.Replace("\"score\"", "\"meta.code\"", StringComparison.Ordinal)), Schema, out var routing));
        Assert.IsTrue(routing!.TryMapOutput(values, ignored, out var routed));
        Assert.AreEqual(409, routed!.Values["count"].GetInt32());
        Assert.IsFalse(routing.TryMapOutput(values, """{"meta":{"code":404}}""", out _));
        foreach (var codes in new[] { "[]", "[0]", "[1,1]", "[1.5]", "[2147483648]", "null" })
            Assert.IsFalse(WorkflowConnectorPolicy.TryRead(Json(configured.Replace("[409]", codes, StringComparison.Ordinal)), Schema, out _));
    }

    [TestMethod]
    public void Nested_outputs_and_business_codes_are_rechecked_before_any_write()
    {
        var config = Json(Valid.Replace("\"score\"", "\"data.user.score\"", StringComparison.Ordinal)
            .Replace("\"inputFields\"", "\"codePath\":\"meta.code\",\"acceptedCodes\":[0,200],\"inputFields\"", StringComparison.Ordinal));
        Assert.IsTrue(WorkflowConnectorPolicy.TryRead(config, Schema, out var policy));
        var values = Values("""{"title":"Example","count":1}""");
        Assert.IsTrue(policy!.TryMapOutput(values, """{"meta":{"code":0},"data":{"user":{"score":4}}}""", out var output));
        Assert.AreEqual(4, output!.Values["count"].GetInt32());
        foreach (var json in new[] {
            """{"meta":{"code":9},"data":{"user":{"score":4}}}""",
            """{"meta":{"code":"0"},"data":{"user":{"score":4}}}""",
            """{"meta":{"code":0,"code":200},"data":{"user":{"score":4}}}""",
            """{"meta":{"code":0},"data":{"user":{"score":4,"score":5}}}""",
            """{"meta":{"code":0},"data":{"user":[]}}""",
            """{"meta":{"code":0},"data.user.score":4}""",
            """{"meta":{"code":0},"data":{"user":{"score":4}},"data.user.score":7}""",
            """{"data":{"user":{"score":4}}}""" })
        {
            Assert.IsFalse(policy.TryMapOutput(values, json, out var invalid), json);
            Assert.IsNull(invalid);
        }
        Assert.AreEqual(1, values["count"].GetInt32());
    }

    [TestMethod]
    public void Output_projection_uses_schema_write_access_and_preserves_the_fixed_input()
    {
        Assert.IsTrue(WorkflowConnectorPolicy.TryRead(Json(Valid), Schema, out var policy));
        var input = Values("""{"title":"Example","count":1,"private":"kept"}""");
        Assert.IsTrue(policy!.TryMapOutput(input, """{"score":7,"ignored":"server data"}""", out var output));
        Assert.AreEqual(7, output!.Values["count"].GetInt32()); Assert.AreEqual(1, input["count"].GetInt32());
        Assert.HasCount(1, output.Patch); Assert.AreEqual("kept", output.Values["private"].GetString());
    }

    [TestMethod]
    [DataRow("{\"score\":\"7\"}")]
    [DataRow("{\"score\":1.5}")]
    [DataRow("{\"other\":7}")]
    [DataRow("{\"score\":7,\"score\":8}")]
    [DataRow("[7]")]
    public void Invalid_or_ambiguous_results_never_partially_apply(string result)
    {
        Assert.IsTrue(WorkflowConnectorPolicy.TryRead(Json(Valid), Schema, out var policy));
        Assert.IsFalse(policy!.TryMapOutput(Values("""{"title":"Example"}"""), result, out var output)); Assert.IsNull(output);
    }

    [TestMethod]
    [DataRow("\"connectorVersion\":2", "\"connectorVersion\":\"2\"")]
    [DataRow("\"connectorVersion\":2", "\"connectorVersion\":0")]
    [DataRow("\"inputFields\":{\"subject\":\"title\"}", "\"inputFields\":{\"subject\":\"private\"}")]
    [DataRow("\"outputFields\":{\"count\":\"score\"}", "\"outputFields\":{\"title\":\"score\"}")]
    [DataRow("\"connectorKey\":\"credit.check\"", "\"connectorKey\":\"credit.check\",\"url\":\"https://example.test\"")]
    [DataRow("\"outputFields\":{\"count\":\"score\"}", "\"outputFields\":{\"count\":\"result.score\",\"count\":\"other\"}")]
    public void Unknown_config_ungranted_fields_and_non_numeric_versions_fail_closed(string old, string replacement) =>
        Assert.IsFalse(WorkflowConnectorPolicy.TryRead(Json(Valid.Replace(old, replacement, StringComparison.Ordinal)), Schema, out _));

    [TestMethod]
    public void Required_target_cannot_be_cleared_and_unbound_policy_cannot_execute()
    {
        var config = Json(Valid.Replace("\"title\":\"readOnly\"", "\"title\":\"required\"", StringComparison.Ordinal)
            .Replace("\"outputFields\":{\"count\":\"score\"}", "\"outputFields\":{\"title\":\"name\"}", StringComparison.Ordinal));
        Assert.IsTrue(WorkflowConnectorPolicy.TryRead(config, Schema, out var policy));
        Assert.IsFalse(policy!.TryMapOutput(Values("""{"title":"Example"}"""), """{"name":null}""", out _));
        Assert.IsTrue(WorkflowConnectorPolicy.TryRead(config, null, out var unbound));
        Assert.IsFalse(unbound!.TryCreateInput(Values("""{"title":"Example"}"""), out _));
        Assert.IsFalse(unbound.TryMapOutput(Values("""{"title":"Example"}"""), """{"name":"Result"}""", out _));
    }
    private static JsonElement Json(string value) { using var document = JsonDocument.Parse(value); return document.RootElement.Clone(); }
    private static IReadOnlyDictionary<string, JsonElement> Values(string value) => Json(value).EnumerateObject().ToDictionary(item => item.Name, item => item.Value.Clone(), StringComparer.Ordinal);
}
