using System.Text.Json;
using Full.NET.Modules.Workflow.Domain;

namespace Full.NET.UnitTests.Workflow;

/// <summary>单元测试（工作流）：Workflow Node Field Policy。</summary>
[TestClass]
public sealed class WorkflowNodeFieldPolicyTests
{
    [TestMethod]
    public void Draft_inheritance_is_frozen_per_node_and_does_not_share_human_fields_with_cc()
    {
        var draft = new WorkflowDefinitionDraft(1, [
            Node("start", "start", """{"nextNodeKeys":["review"],"humanFieldDefaults":{"reason":"readOnly","secret":"hidden","decision":"required"},"ccFieldDefaults":{"reason":"readOnly","decision":"readOnly"}}"""),
            Node("review", "human.approval", """{"nextNodeKeys":["copy"],"fieldPolicies":{"reason":"editable"}}"""),
            Node("copy", "notify.cc", """{"nextNodeKeys":["end"],"recipientPolicy":{"sources":[{"resolverKindKey":"initiator"}]},"fieldPolicies":{"decision":"hidden"}}"""),
            Node("end", "end", "{}")]);
        var schema = Schema();
        var compiled = WorkflowDefinitionCompiler.Compile(draft, schema);
        Assert.IsTrue(compiled.IsSuccess, compiled.ErrorCode);
        var json = compiled.Value!.CanonicalJson;
        Assert.IsFalse(json.Contains("FieldDefaults", StringComparison.Ordinal));
        Assert.IsTrue(draft.Nodes[0].Config.TryGetProperty("humanFieldDefaults", out _));
        Assert.IsTrue(WorkflowNodeFieldPolicy.TryResolve(json, "review", schema, out var policy));
        var values = ParseObject("""{"secret":"private"}""");
        Assert.IsFalse(policy!.IsVisible("secret"));
        Assert.IsFalse(policy.TryApplyPatch(schema, values, ParseElement("{}"), out _));
        Assert.IsFalse(policy.TryApplyPatch(schema, values, ParseElement("""{"secret":"x","decision":"yes"}"""), out _));
        Assert.IsTrue(policy.TryApplyPatch(schema, values, ParseElement("""{"reason":"changed","decision":"yes"}"""), out _));
        var copy = ParseElement(json).GetProperty("nodes").EnumerateArray().Single(n => n.GetProperty("nodeKey").GetString() == "copy");
        CollectionAssert.AreEquivalent(new[] { "reason" }, WorkflowCcVisibility.ReadableFields(copy.GetProperty("config")).ToArray());
    }

    [TestMethod]
    public void Invalid_defaults_are_rejected_even_if_no_node_uses_the_setting()
    {
        foreach (var field in new[] { """ "humanFieldDefaults":{"unknown":"hidden"}""", """ "humanFieldDefaults":{"reason":"write"}""",
            """ "humanFieldDefaults":{"reason":"hidden","reason":"editable"}""", """ "ccFieldDefaults":{"reason":"editable"}""",
            """ "ccFieldDefaults":{"unknown":"readOnly"}""", """ "ccFieldDefaults":null""" })
        {
            var draft = new WorkflowDefinitionDraft(1, [
                Node("start", "start", "{\"nextNodeKeys\":[\"review\"]," + field + "}"),
                Node("review", "human.approval", """{"nextNodeKeys":["end"],"fieldPolicies":{"reason":"readOnly"}}"""),
                Node("end", "end", "{}")]);
            Assert.IsFalse(WorkflowDefinitionCompiler.Compile(draft, Schema()).IsSuccess, field);
        }
    }

    [TestMethod]
    public void CreateView_removes_hidden_fields_from_schema_submission_and_visible_policies()
    {
        var schema = Schema();
        var policy = Resolve(schema);
        var values = ParseObject("{\"reason\":\"original\",\"secret\":\"classified\",\"decision\":\"yes\"}");

        var result = policy.CreateView(schema, values);

        CollectionAssert.AreEqual(
            new[] { "reason", "decision" },
            result.Schema.Sections.SelectMany(section => section.Fields)
                .Select(field => field.FieldKey).ToArray());
        CollectionAssert.AreEquivalent(
            new[] { "reason", "decision" },
            result.Values.Keys.ToArray());
        CollectionAssert.AreEquivalent(
            new[] { "reason", "decision" },
            result.FieldPolicies.Keys.ToArray());
    }

    [TestMethod]
    [DataRow("{\"reason\":\"changed\"}")]
    [DataRow("{\"secret\":\"leaked\"}")]
    [DataRow("{\"unknown\":\"value\"}")]
    public void TryApplyPatch_rejects_read_only_hidden_and_unknown_fields(string patchJson)
    {
        var schema = Schema();
        var policy = Resolve(schema);

        var accepted = policy.TryApplyPatch(
            schema,
            ParseObject("{\"reason\":\"original\",\"secret\":\"classified\",\"decision\":\"yes\"}"),
            ParseElement(patchJson),
            out _);

        Assert.IsFalse(accepted);
    }

    [TestMethod]
    public void TryApplyPatch_enforces_node_required_policy_after_merge()
    {
        var schema = Schema();
        var policy = Resolve(schema);
        var values = ParseObject("{\"reason\":\"original\",\"secret\":\"classified\"}");

        Assert.IsFalse(policy.TryApplyPatch(schema, values, ParseElement("{}"), out _));
        Assert.IsTrue(policy.TryApplyPatch(
            schema, values, ParseElement("{\"decision\":\"approved\"}"), out var patched));
        Assert.AreEqual("approved", patched!["decision"].GetString());
    }

    private static WorkflowNodeFieldPolicy Resolve(WorkflowFormSchema schema)
    {
        var compiled = WorkflowDefinitionCompiler.Compile(
            new WorkflowDefinitionDraft(1,
            [
                Node("start", "start", "{\"nextNodeKeys\":[\"approve\"]}"),
                Node("approve", "human.approval",
                    "{\"nextNodeKeys\":[\"end\"],\"fieldPolicies\":{\"reason\":\"readOnly\",\"secret\":\"hidden\",\"decision\":\"required\"}}"),
                Node("end", "end", "{}"),
            ]),
            schema);
        Assert.IsTrue(compiled.IsSuccess);
        Assert.IsTrue(WorkflowNodeFieldPolicy.TryResolve(
            compiled.Value!.CanonicalJson, "approve", schema, out var policy));
        return policy!;
    }

    private static WorkflowFormSchema Schema() =>
        new(1, 1,
        [
            new WorkflowFormSection("main",
            [
                Field("reason"),
                Field("secret"),
                Field("decision"),
            ]),
        ]);

    private static WorkflowFormField Field(string key) =>
        new(key, "text", false, new Dictionary<string, JsonElement>());

    private static WorkflowNodeDraft Node(string key, string type, string json) =>
        new(key, type, 1, ParseElement(json));

    private static JsonElement ParseElement(string json) =>
        JsonDocument.Parse(json).RootElement.Clone();

    private static Dictionary<string, JsonElement> ParseObject(string json) =>
        ParseElement(json).EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.Clone(), StringComparer.Ordinal);
}
