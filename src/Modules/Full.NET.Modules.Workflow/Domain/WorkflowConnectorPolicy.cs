using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>HTTP 成功后按已绑定的业务码策略决定结果处置。</summary>
internal enum WorkflowResponseAction { Invalid, Reject, Apply, Ignore, Terminate, Route }

/// <summary>连接器节点只引用固定目录版本和声明的参数映射，不携带网络目标、凭据或可执行表达式。</summary>
internal sealed record WorkflowConnectorPolicy(string ConnectorKey, int ConnectorVersion,
    IReadOnlyDictionary<string, string> InputFields, IReadOnlyDictionary<string, string> OutputFields,
    IReadOnlyDictionary<string, string> FieldPolicies, WorkflowFormSchema? Schema)
{
    public IReadOnlyDictionary<string, JsonElement> InputConstants { get; private init; } = new Dictionary<string, JsonElement>();
    public int? TimeoutSeconds { get; private init; }
    public string? CodePath { get; private init; }
    public IReadOnlySet<int>? AcceptedCodes { get; private init; }
    public IReadOnlySet<int>? IgnoredCodes { get; private init; }
    public IReadOnlySet<int>? TerminateCodes { get; private init; }
    public IReadOnlyDictionary<int, string> RouteCodes { get; private init; } = new Dictionary<int, string>();
    public IReadOnlySet<int>? RejectedCodes { get; private init; }
    public WorkflowResponseAction DefaultCodeAction { get; private init; } = WorkflowResponseAction.Reject;
    public string? DefaultNextNodeKey { get; private init; }
    public bool CanRoute => RouteCodes.Count != 0 || DefaultNextNodeKey is not null;
    public IEnumerable<string> RouteTargets => DefaultNextNodeKey is { } key ? RouteCodes.Values.Append(key) : RouteCodes.Values;
    internal const int MaximumMappings = 16;
    internal const int MaximumResponseBytes = 65536;
    public bool CanRead(string fieldKey) => FieldPolicies.TryGetValue(fieldKey, out var access) && access != "hidden";

    public static bool TryRead(JsonElement config, WorkflowFormSchema? schema, out WorkflowConnectorPolicy? policy)
    {
        policy = null;
        if (!UniqueObject(config) || !config.TryGetProperty("connectorPolicy", out var connector) || !UniqueObject(connector) ||
            connector.EnumerateObject().Any(item => item.Name is not ("connectorKey" or "connectorVersion" or "inputFields" or "inputConstants" or "outputFields" or "timeoutSeconds" or "codePath" or "acceptedCodes" or "ignoredCodes" or "terminateCodes" or "routeCodes" or "rejectedCodes" or "defaultCodeAction")) ||
            !ReadKey(connector, "connectorKey", out var key) || !connector.TryGetProperty("connectorVersion", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number < 1 ||
            !ReadMap(connector, "inputFields", out var inputs) || !ReadMap(connector, "outputFields", out var outputs) ||
            !config.TryGetProperty("fieldPolicies", out var permissions) || !UniqueObject(permissions)) return false;
        var access = new Dictionary<string, string>(StringComparer.Ordinal);
        var fields = schema?.Sections.SelectMany(section => section.Fields).ToDictionary(field => field.FieldKey, StringComparer.Ordinal);
        foreach (var field in permissions.EnumerateObject())
        {
            if (!ValidKey(field.Name) || fields is not null && !fields.ContainsKey(field.Name) || field.Value.ValueKind != JsonValueKind.String ||
                field.Value.GetString() is not ("hidden" or "readOnly" or "editable" or "required")) return false;
            access.Add(field.Name, field.Value.GetString()!);
        }
        if (inputs!.Values.Any(field => !access.TryGetValue(field, out var mode) || mode == "hidden") ||
            outputs!.Keys.Any(field => !access.TryGetValue(field, out var mode) || mode is not ("editable" or "required"))) return false;
        // 同一请求参数只能有一个来源。常量随定义保存，不能作为表单字段授权或凭据引用。
        var constants = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (connector.TryGetProperty("inputConstants", out var literals))
        {
            if (!UniqueObject(literals) || inputs.Count + literals.EnumerateObject().Count() > MaximumMappings) return false;
            foreach (var item in literals.EnumerateObject())
            {
                if (!ValidKey(item.Name) || inputs.ContainsKey(item.Name) || !IsScalar(item.Value)) return false;
                constants.Add(item.Name, item.Value.Clone());
            }
        }
        if (outputs.Values.Any(path => !WorkflowConnectorParameters.ValidPath(path))) return false;
        int? timeout = null;
        if (connector.TryGetProperty("timeoutSeconds", out var duration))
        {
            if (duration.ValueKind != JsonValueKind.Number || !duration.TryGetInt32(out var seconds) || seconds is < 1 or > 120) return false;
            timeout = seconds;
        }
        string? codePath = null;
        var seen = new HashSet<int>();
        if (!ReadCodes(connector, "acceptedCodes", seen, out var accepted) ||
            !ReadCodes(connector, "rejectedCodes", seen, out var rejected) ||
            !ReadCodes(connector, "ignoredCodes", seen, out var ignored) ||
            !ReadCodes(connector, "terminateCodes", seen, out var terminate)) return false;
        if (accepted is not null)
        {
            if (!ReadKey(connector, "codePath", out codePath) || !WorkflowConnectorParameters.ValidPath(codePath!)) return false;
        }
        else if (connector.TryGetProperty("codePath", out _) || ignored is not null || terminate is not null || rejected is not null) return false;

        // 默认动作只处理合法但没有命中规则的业务码。协议错误和网络故障仍按调用失败处理。
        var fallback = WorkflowResponseAction.Reject;
        string? defaultNext = null;
        if (connector.TryGetProperty("defaultCodeAction", out var rule))
        {
            if (accepted is null || !UniqueObject(rule) || !rule.TryGetProperty("action", out var action) ||
                action.ValueKind != JsonValueKind.String) return false;
            fallback = action.GetString() switch
            {
                "ignore" => WorkflowResponseAction.Ignore,
                "terminate" => WorkflowResponseAction.Terminate,
                "route" => WorkflowResponseAction.Route,
                _ => WorkflowResponseAction.Invalid
            };
            if (fallback == WorkflowResponseAction.Invalid) return false;
            if (fallback == WorkflowResponseAction.Route)
            {
                if (rule.EnumerateObject().Count() != 2 || !rule.TryGetProperty("nextNodeKey", out var destination) ||
                    destination.ValueKind != JsonValueKind.String || !WorkflowNodeKeyValidator.IsValid(destination.GetString())) return false;
                defaultNext = destination.GetString();
            }
            else if (rule.EnumerateObject().Count() != 1) return false;
        }
        var routes = new Dictionary<int, string>();
        if (connector.TryGetProperty("routeCodes", out var items))
        {
            if (accepted is null || items.ValueKind != JsonValueKind.Array || items.GetArrayLength() is < 1 or > 16) return false;
            foreach (var item in items.EnumerateArray())
            {
                if (!UniqueObject(item) || item.EnumerateObject().Count() != 2 ||
                    !item.TryGetProperty("code", out var code) || code.ValueKind != JsonValueKind.Number ||
                    !code.TryGetInt32(out var status) || !seen.Add(status) ||
                    !item.TryGetProperty("nextNodeKey", out var target) || target.ValueKind != JsonValueKind.String ||
                    !WorkflowNodeKeyValidator.IsValid(target.GetString())) return false;
                routes.Add(status, target.GetString()!);
            }
        }
        policy = new(key!, number, inputs, outputs, access, schema)
        {
            InputConstants = constants, TimeoutSeconds = timeout, CodePath = codePath, AcceptedCodes = accepted, IgnoredCodes = ignored, TerminateCodes = terminate, RouteCodes = routes,
            RejectedCodes = rejected, DefaultCodeAction = fallback, DefaultNextNodeKey = defaultNext
        };
        return true;
    }

    private static bool IsScalar(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!.Length is > 0 and <= 1024,
        JsonValueKind.True or JsonValueKind.False => true,
        JsonValueKind.Number => value.TryGetInt64(out var number) && number is >= -9007199254740991 and <= 9007199254740991,
        _ => false
    };

    /// <summary>只发送显式常量和已授权的固定输入字段；缺少映射源不能用最新表单或默认值偷偷替代。</summary>
    public bool TryCreateInput(IReadOnlyDictionary<string, JsonElement> values, out string? json)
    {
        json = null;
        if (Schema is null || !WorkflowFormValueValidator.Validate(Schema, values) || InputFields.Values.Any(field => !values.ContainsKey(field))) return false;
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var key in InputFields.Keys.Concat(InputConstants.Keys).Order(StringComparer.Ordinal))
            {
                writer.WritePropertyName(key);
                if (InputConstants.TryGetValue(key, out var literal)) literal.WriteTo(writer);
                else values[InputFields[key]].WriteTo(writer);
            }
            writer.WriteEndObject();
        }
        if (buffer.WrittenCount > 131072) return false;
        json = Encoding.UTF8.GetString(buffer.WrittenSpan);
        return true;
    }

    /// <summary>只在 HTTP 成功后识别业务码。缺失或类型错误不允许当成成功，重放时执行同一判断。</summary>
    public WorkflowResponseAction ResponseAction(JsonElement response) => ResponseAction(response, out _);

    private WorkflowResponseAction ResponseAction(JsonElement response, out string? route)
    {
        route = null;
        if (CodePath is null) return WorkflowResponseAction.Apply;
        if (!WorkflowConnectorParameters.TryReadPath(response, CodePath, out var code) ||
            code.ValueKind != JsonValueKind.Number || !code.TryGetInt32(out var status)) return WorkflowResponseAction.Invalid;
        if (AcceptedCodes!.Contains(status)) return WorkflowResponseAction.Apply;
        if (RouteCodes.TryGetValue(status, out route)) return WorkflowResponseAction.Route;
        if (IgnoredCodes?.Contains(status) == true) return WorkflowResponseAction.Ignore;
        if (TerminateCodes?.Contains(status) == true) return WorkflowResponseAction.Terminate;
        if (RejectedCodes?.Contains(status) == true) return WorkflowResponseAction.Reject;
        route = DefaultNextNodeKey;
        return DefaultCodeAction;
    }

    /// <summary>同一业务码只能命中一个动作，默认未登记的码仍挂起等待对账。</summary>
    private static bool ReadCodes(JsonElement connector, string name, HashSet<int> seen, out HashSet<int>? codes)
    {
        codes = null;
        if (!connector.TryGetProperty(name, out var list)) return true;
        if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() is < 1 or > 16) return false;
        codes = [];
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out var n) || !seen.Add(n)) return false;
            codes.Add(n);
        }
        return true;
    }

    public bool TryMapOutput(IReadOnlyDictionary<string, JsonElement> input, string responseJson,
        out WorkflowFieldMutationOutput? output) =>
        TryMapOutput(input, responseJson, out output, out var action, out _) && action is not (WorkflowResponseAction.Terminate or WorkflowResponseAction.Route);

    /// <summary>仅同步接纳方可以消费终止动作，异步屏障不能把终止当成普通成功。</summary>
    public bool TryMapOutput(IReadOnlyDictionary<string, JsonElement> input, string responseJson,
        out WorkflowFieldMutationOutput? output, out WorkflowResponseAction action, out string? route)
    {
        route = null;
        output = null;
        action = WorkflowResponseAction.Invalid;
        if (Schema is null || Encoding.UTF8.GetByteCount(responseJson) > MaximumResponseBytes || !WorkflowFormValueValidator.Validate(Schema, input)) return false;
        try
        {
            using var response = JsonDocument.Parse(responseJson, new JsonDocumentOptions { MaxDepth = 32 });
            if (!UniqueObject(response.RootElement)) return false;
            action = ResponseAction(response.RootElement, out route);
            if (action is WorkflowResponseAction.Invalid or WorkflowResponseAction.Reject) return false;
            // 忽略或跳转时只允许回填业务码。错误载荷中的其他字段即使存在也不可信。
            var selected = action switch
            {
                WorkflowResponseAction.Apply => OutputFields.ToArray(),
                WorkflowResponseAction.Ignore or WorkflowResponseAction.Route => OutputFields.Where(pair => pair.Value == CodePath).ToArray(),
                _ => []
            };
            if (selected.Length == 0)
            {
                output = new(input.ToDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal), new Dictionary<string, JsonElement>(), false);
                return true;
            }
            var buffer = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(buffer))
            {
                writer.WriteStartObject(); writer.WritePropertyName("fieldPolicies"); writer.WriteStartObject();
                foreach (var access in FieldPolicies.OrderBy(pair => pair.Key, StringComparer.Ordinal)) writer.WriteString(access.Key, access.Value);
                writer.WriteEndObject(); writer.WritePropertyName("mutationPolicy"); writer.WriteStartObject();
                writer.WritePropertyName("assignments"); writer.WriteStartArray();
                foreach (var mapping in selected.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                {
                    if (!WorkflowConnectorParameters.TryReadPath(response.RootElement, mapping.Value, out var value) ||
                        value.ValueKind == JsonValueKind.Undefined) return false;
                    writer.WriteStartObject(); writer.WriteString("fieldKey", mapping.Key); writer.WritePropertyName("value"); value.WriteTo(writer); writer.WriteEndObject();
                }
                writer.WriteEndArray(); writer.WriteEndObject(); writer.WriteEndObject();
            }
            using var config = JsonDocument.Parse(buffer.WrittenMemory);
            return WorkflowFieldMutationPolicy.TryRead("data.modify", config.RootElement, Schema, out var mutation) && mutation!.TryApply(input, out output);
        }
        catch (JsonException) { return false; }
    }

    private static bool ReadMap(JsonElement value, string property, out IReadOnlyDictionary<string, string>? result)
    {
        result = null;
        if (!value.TryGetProperty(property, out var map) || !UniqueObject(map) || map.EnumerateObject().Count() > MaximumMappings) return false;
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in map.EnumerateObject())
        {
            if (!ValidKey(item.Name) || item.Value.ValueKind != JsonValueKind.String || !ValidKey(item.Value.GetString())) return false;
            fields.Add(item.Name, item.Value.GetString()!);
        }
        result = fields;
        return true;
    }
    private static bool ReadKey(JsonElement value, string property, out string? key)
    {
        key = null;
        if (!value.TryGetProperty(property, out var item) || item.ValueKind != JsonValueKind.String || !ValidKey(item.GetString())) return false;
        key = item.GetString(); return true;
    }
    private static bool ValidKey(string? key) => key?.Length <= 64 && WorkflowNodeKeyValidator.IsValid(key) && key is not ("__proto__" or "prototype" or "constructor");
    private static bool UniqueObject(JsonElement value) => value.ValueKind == JsonValueKind.Object &&
        value.EnumerateObject().Select(item => item.Name).Distinct(StringComparer.Ordinal).Count() == value.EnumerateObject().Count();
}
