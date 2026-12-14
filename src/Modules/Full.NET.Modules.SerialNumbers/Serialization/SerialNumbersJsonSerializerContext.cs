using System.Text.Json;
using System.Text.Json.Serialization;
using Full.NET.Abstractions.Results;
using Full.NET.Modules.SerialNumbers.Contracts;

namespace Full.NET.Modules.SerialNumbers.Serialization;

/// <summary>为已登记的流水号管理与规则审批契约提供静态 JSON 元数据，使 Native AOT 不依赖反射。</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ChangeSerialNumberRuleStatusRequest))]
[JsonSerializable(typeof(CreateSerialNumberRuleRequest))]
[JsonSerializable(typeof(PagedResult<SerialNumberRuleResponse>))]
[JsonSerializable(typeof(PreviewSerialNumberRequest))]
[JsonSerializable(typeof(SerialNumberPreviewResponse))]
[JsonSerializable(typeof(SerialNumberRuleResponse))]
[JsonSerializable(typeof(SerialRuleFieldChange))]
[JsonSerializable(typeof(SerialRuleFieldChange[]))]
[JsonSerializable(typeof(SerialRuleUpdateApprovalPreviewResponse))]
[JsonSerializable(typeof(SerialRuleUpdateApprovalSubmissionResponse))]
[JsonSerializable(typeof(SubmitSerialRuleUpdateApprovalRequest))]
[JsonSerializable(typeof(SerialRuleDisableApprovalPreviewResponse))]
[JsonSerializable(typeof(SerialRuleDisableApprovalSubmissionResponse))]
[JsonSerializable(typeof(SubmitSerialRuleDisableApprovalRequest))]
[JsonSerializable(typeof(UpdateSerialNumberRuleRequest))]
internal partial class SerialNumbersJsonSerializerContext
    : JsonSerializerContext;
