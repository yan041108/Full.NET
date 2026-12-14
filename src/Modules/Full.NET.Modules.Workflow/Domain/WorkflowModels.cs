// 工作流领域模型与不变量；定义、实例与节点状态的内部表示。
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>定义草稿的内部表示，声明工作流种类和参与编译的节点。</summary>
/// <param name="SchemaVersion">草稿结构版本。</param>
/// <param name="Nodes">定义中的节点草稿集合。</param>
/// <param name="WorkflowKindKey">工作流种类稳定键；省略时使用审批类型。</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WorkflowDefinitionDraft(
    int SchemaVersion,
    IReadOnlyList<WorkflowNodeDraft> Nodes,
    string WorkflowKindKey = "approval");

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WorkflowNodeDraft(
    string NodeKey,
    string NodeTypeKey,
    int NodeSchemaVersion,
    JsonElement Config,
    // 依赖属于图的因果关系，不放进各节点的业务配置或信任客户端执行状态。
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? AwaitActivityNodeKeys = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WorkflowFormSchema(
    int SchemaVersion,
    int AdapterVersion,
    IReadOnlyList<WorkflowFormSection> Sections);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WorkflowFormSection(
    string SectionKey,
    IReadOnlyList<WorkflowFormField> Fields);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WorkflowFormField(
    string FieldKey,
    string FieldTypeKey,
    bool Required,
    IReadOnlyDictionary<string, JsonElement> Constraints);

internal sealed record WorkflowCompiledArtifact(string CanonicalJson, string ContentHash);

internal sealed record WorkflowCompilationResult(
    bool IsSuccess,
    WorkflowCompiledArtifact? Value,
    string? ErrorCode)
{
    public static WorkflowCompilationResult Success(WorkflowCompiledArtifact value) =>
        new(true, value, null);

    public static WorkflowCompilationResult Failure(string errorCode) =>
        new(false, null, errorCode);
}
