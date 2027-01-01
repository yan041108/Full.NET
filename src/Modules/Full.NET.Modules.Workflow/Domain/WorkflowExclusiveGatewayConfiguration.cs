using System.Text.Json;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>解析排他网关的闭合配置，并在发布期绑定表单字段协议。</summary>
internal static class WorkflowExclusiveGatewayConfiguration
{
    private const int MaximumKeyLength = 128;

    /// <summary>读取排他网关配置；未提供表单架构时仅执行结构校验。</summary>
    /// <param name="config">排他网关节点配置。</param>
    /// <param name="formSchema">可选的已发布表单架构。</param>
    /// <param name="definition">成功解析且可用于运行时求值的网关定义。</param>
    /// <returns>配置形状、条件类型和目标集合均有效时返回 <see langword="true"/>。</returns>
    public static bool TryRead(
        JsonElement config,
        WorkflowFormSchema? formSchema,
        out WorkflowExclusiveGatewayDefinition? definition)
    {
        definition = null;
        if (config.ValueKind != JsonValueKind.Object ||
            !HasOnlyProperties(config, "nodeName", "nextNodeKeys", "branches", "defaultNextNodeKey", "defaultBranchName") ||
            !WorkflowGatewayLimits.HasValidOptionalBranchName(config, "defaultBranchName") ||
            !TryReadOptionalNodeName(config) ||
            !TryReadStableKey(config, "defaultNextNodeKey", out var defaultNextNodeKey) ||
            !TryReadKeyArray(config, "nextNodeKeys", out var nextNodeKeys) ||
            !config.TryGetProperty("branches", out var branchesElement) ||
            branchesElement.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var branchElements = branchesElement.EnumerateArray().ToArray();
        if (branchElements.Length < WorkflowGatewayLimits.MinimumBranches("gateway.exclusive") ||
            branchElements.Length > WorkflowGatewayLimits.MaximumBranches("gateway.exclusive"))
        {
            return false;
        }

        var fields = formSchema?.Sections
            .SelectMany(section => section.Fields)
            .ToDictionary(field => field.FieldKey, StringComparer.Ordinal);
        var branches = new List<WorkflowExclusiveGatewayBranch>(branchElements.Length);
        var branchKeys = new HashSet<string>(StringComparer.Ordinal);
        var targetKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var branchElement in branchElements)
        {
            if (!TryReadBranch(branchElement, fields, out var branch) ||
                !branchKeys.Add(branch!.BranchKey) ||
                !targetKeys.Add(branch.NextNodeKey))
            {
                return false;
            }

            branches.Add(branch);
        }

        // 默认目标也必须唯一，避免两个分支在配置层产生无法辨识的同一出口。
        if (!targetKeys.Add(defaultNextNodeKey))
        {
            return false;
        }

        var expectedTargets = branches.Select(branch => branch.NextNodeKey)
            .Append(defaultNextNodeKey)
            .ToArray();
        if (!nextNodeKeys.SequenceEqual(expectedTargets, StringComparer.Ordinal))
        {
            return false;
        }

        definition = new WorkflowExclusiveGatewayDefinition(branches, defaultNextNodeKey);
        return true;
    }

    /// <summary>读取单个带闭合条件的网关分支，供排他与包容网关复用。</summary>
    /// <param name="element">分支 JSON。</param>
    /// <param name="fields">可选的表单字段索引。</param>
    /// <param name="branch">解析后的分支。</param>
    /// <returns>分支键、目标和条件均有效时返回 <see langword="true"/>。</returns>
    internal static bool TryReadConditionalBranch(
        JsonElement element,
        IReadOnlyDictionary<string, WorkflowFormField>? fields,
        out WorkflowExclusiveGatewayBranch? branch) =>
        TryReadBranch(element, fields, out branch);

    /// <summary>读取单个有序分支。</summary>
    /// <param name="element">分支 JSON。</param>
    /// <param name="fields">可选的表单字段索引。</param>
    /// <param name="branch">解析后的分支。</param>
    /// <returns>分支键、目标和条件均有效时返回 <see langword="true"/>。</returns>
    private static bool TryReadBranch(
        JsonElement element,
        IReadOnlyDictionary<string, WorkflowFormField>? fields,
        out WorkflowExclusiveGatewayBranch? branch)
    {
        branch = null;
        if (element.ValueKind != JsonValueKind.Object ||
            !HasOnlyProperties(element, "branchKey", "nextNodeKey", "condition", "branchName") ||
            !WorkflowGatewayLimits.HasValidOptionalBranchName(element, "branchName") ||
            !TryReadStableKey(element, "branchKey", out var branchKey) ||
            !TryReadStableKey(element, "nextNodeKey", out var nextNodeKey) ||
            !element.TryGetProperty("condition", out var conditionElement) ||
            !TryReadCondition(conditionElement, fields, out var condition, allowInitiator: true))
        {
            return false;
        }

        branch = new WorkflowExclusiveGatewayBranch(branchKey, nextNodeKey, condition!);
        return true;
    }

    /// <summary>读取一个只允许单字段比较的闭合条件。</summary>
    /// <param name="element">条件 JSON。</param>
    /// <param name="fields">可选的表单字段索引。</param>
    /// <param name="condition">解析后的条件。</param>
    /// <returns>条件协议有效时返回 <see langword="true"/>。</returns>
    internal static bool TryReadCondition(
        JsonElement element,
        IReadOnlyDictionary<string, WorkflowFormField>? fields,
        out WorkflowExclusiveGatewayCondition? condition, bool allowInitiator = false)
    {
        var remaining = 64;
        return TryReadCondition(element, fields, 0, ref remaining, out condition, allowInitiator);
    }

    // 所有递归共享节点预算，在递归前检查深度和形状，拒绝无限或空的组合表达式。
    private static bool TryReadCondition(JsonElement element,
        IReadOnlyDictionary<string, WorkflowFormField>? fields, int depth, ref int remaining,
        out WorkflowExclusiveGatewayCondition? condition, bool allowInitiator)
    {
        condition = null;
        if (depth >= 8 || --remaining < 0 || element.ValueKind != JsonValueKind.Object) return false;
        if (element.TryGetProperty("operator", out var logical) && logical.ValueKind == JsonValueKind.String &&
            logical.GetString() is "and" or "or")
        {
            if (!HasOnlyProperties(element, "operator", "conditions") ||
                !element.TryGetProperty("conditions", out var children) || children.ValueKind != JsonValueKind.Array ||
                children.GetArrayLength() is < 2 or > 16) return false;
            var parsed = new List<WorkflowExclusiveGatewayCondition>();
            foreach (var child in children.EnumerateArray())
            {
                if (!TryReadCondition(child, fields, depth + 1, ref remaining, out var item, allowInitiator)) return false;
                parsed.Add(item!);
            }
            if (logical.GetString() == "and" && parsed.Count == 2 && !WorkflowExclusiveGatewayCondition.IsValidRange(parsed[0], parsed[1])) return false;
            condition = new("", default, null, null) { LogicalOperator = logical.GetString(), Conditions = parsed };
            return true;
        }
        if (allowInitiator && element.TryGetProperty("initiatorTitle", out var titleConfig))
        {
            if (!HasOnlyProperties(element, "operator", "initiatorTitle") || logical.ValueKind != JsonValueKind.String ||
                !WorkflowInitiatorTitle.TryRead(titleConfig, logical.GetString(), out var title)) return false;
            condition = new("", WorkflowExclusiveGatewayOperator.In, null, null) { Initiator = new([], title: title) };
            return true;
        }
        if (allowInitiator && element.TryGetProperty("initiatorLevel", out var levelConfig))
        {
            if (!HasOnlyProperties(element, "operator", "initiatorLevel") || logical.ValueKind != JsonValueKind.String ||
                !WorkflowInitiatorLevel.TryRead(levelConfig, logical.GetString(), out var level)) return false;
            condition = new("", WorkflowExclusiveGatewayOperator.In, null, null) { Initiator = new([], level) };
            return true;
        }
        if (allowInitiator && element.TryGetProperty("initiatorScope", out var scope))
        {
            if (!HasOnlyProperties(element, "operator", "initiatorScope") ||
                !TryReadOperator(element, out var op) || op is not (WorkflowExclusiveGatewayOperator.In or WorkflowExclusiveGatewayOperator.NotIn) ||
                !WorkflowStartAccess.TryReadScope(scope, out var sources, allowPrimaryLeader: true)) return false;
            condition = new("", op, null, null) { Initiator = new(sources) };
            return true;
        }
        if (element.ValueKind != JsonValueKind.Object ||
            !TryReadStableKey(element, "fieldKey", out var fieldKey) ||
            !TryReadOperator(element, out var gatewayOperator))
        {
            return false;
        }

        var isEmptyOperator = gatewayOperator is WorkflowExclusiveGatewayOperator.IsEmpty or
            WorkflowExclusiveGatewayOperator.IsNotEmpty;
        var hasExpectedValue = element.TryGetProperty("value", out var expectedValue);
        if (!HasOnlyConditionProperties(element, isEmptyOperator) ||
            (isEmptyOperator ? hasExpectedValue : !hasExpectedValue))
        {
            return false;
        }

        var collection = gatewayOperator is WorkflowExclusiveGatewayOperator.In or WorkflowExclusiveGatewayOperator.NotIn or
            WorkflowExclusiveGatewayOperator.ContainsAny or WorkflowExclusiveGatewayOperator.ContainsAll;
        if (collection && !IsValidSet(expectedValue)) return false;
        WorkflowFormField? field = null;
        if (fields is not null &&
            (!fields.TryGetValue(fieldKey, out field) ||
             !IsOperatorCompatible(field, gatewayOperator) ||
             (!isEmptyOperator && !(collection && gatewayOperator is WorkflowExclusiveGatewayOperator.In or WorkflowExclusiveGatewayOperator.NotIn
                 ? expectedValue.EnumerateArray().All(item => WorkflowFormValueValidator.IsFieldValueValid(field, item))
                 : WorkflowFormValueValidator.IsFieldValueValid(field, expectedValue)))))
        {
            return false;
        }

        condition = new WorkflowExclusiveGatewayCondition(
            fieldKey,
            gatewayOperator,
            isEmptyOperator ? null : expectedValue.Clone(),
            field);
        return true;
    }

    private static bool IsValidSet(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() is < 1 or > 32) return false;
        var items = value.EnumerateArray().ToArray();
        for (var index = 0; index < items.Length; index++)
        {
            if (items[index].ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False) ||
                items.Take(index).Any(previous => JsonElement.DeepEquals(previous, items[index]))) return false;
        }
        return true;
    }

    /// <summary>检查条件对象是否只包含当前操作符允许的属性。</summary>
    /// <param name="element">条件 JSON。</param>
    /// <param name="isEmptyOperator">是否为空值类操作符。</param>
    /// <returns>对象不存在扩展属性时返回 <see langword="true"/>。</returns>
    private static bool HasOnlyConditionProperties(JsonElement element, bool isEmptyOperator) =>
        isEmptyOperator
            ? HasOnlyProperties(element, "fieldKey", "operator")
            : HasOnlyProperties(element, "fieldKey", "operator", "value");

    /// <summary>读取稳定操作符机器码。</summary>
    /// <param name="element">条件 JSON。</param>
    /// <param name="gatewayOperator">解析后的操作符。</param>
    /// <returns>操作符属于闭合集合时返回 <see langword="true"/>。</returns>
    private static bool TryReadOperator(
        JsonElement element,
        out WorkflowExclusiveGatewayOperator gatewayOperator)
    {
        gatewayOperator = default;
        if (!element.TryGetProperty("operator", out var operatorElement) ||
            operatorElement.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        gatewayOperator = operatorElement.GetString() switch
        {
            "equals" => WorkflowExclusiveGatewayOperator.Equals,
            "notEquals" => WorkflowExclusiveGatewayOperator.NotEquals,
            "greaterThan" => WorkflowExclusiveGatewayOperator.GreaterThan,
            "greaterThanOrEqual" => WorkflowExclusiveGatewayOperator.GreaterThanOrEqual,
            "lessThan" => WorkflowExclusiveGatewayOperator.LessThan,
            "lessThanOrEqual" => WorkflowExclusiveGatewayOperator.LessThanOrEqual,
            "isEmpty" => WorkflowExclusiveGatewayOperator.IsEmpty,
            "isNotEmpty" => WorkflowExclusiveGatewayOperator.IsNotEmpty,
            "in" => WorkflowExclusiveGatewayOperator.In,
            "notIn" => WorkflowExclusiveGatewayOperator.NotIn,
            "containsAny" => WorkflowExclusiveGatewayOperator.ContainsAny,
            "containsAll" => WorkflowExclusiveGatewayOperator.ContainsAll,
            _ => default,
        };
        return gatewayOperator != default;
    }

    /// <summary>检查操作符是否与表单字段类型相容。</summary>
    /// <param name="field">表单字段定义。</param>
    /// <param name="gatewayOperator">待检查的操作符。</param>
    /// <returns>运行时能够无隐式类型转换求值时返回 <see langword="true"/>。</returns>
    private static bool IsOperatorCompatible(
        WorkflowFormField field,
        WorkflowExclusiveGatewayOperator gatewayOperator)
    {
        if (gatewayOperator is WorkflowExclusiveGatewayOperator.IsEmpty or
            WorkflowExclusiveGatewayOperator.IsNotEmpty)
        {
            return true;
        }

        if (gatewayOperator is WorkflowExclusiveGatewayOperator.ContainsAny or WorkflowExclusiveGatewayOperator.ContainsAll)
            return field.FieldTypeKey == "checkbox";
        if (gatewayOperator is WorkflowExclusiveGatewayOperator.Equals or
            WorkflowExclusiveGatewayOperator.NotEquals or WorkflowExclusiveGatewayOperator.In or WorkflowExclusiveGatewayOperator.NotIn)
        {
            return field.FieldTypeKey is "text" or "textarea" or "money" or "decimal" or
                "date" or "time" or "datetime" or "radio" or "select" or "integer" or "switch";
        }

        return field.FieldTypeKey is "money" or "decimal" or "date" or "time" or "datetime" or "integer";
    }

    /// <summary>读取非空、长度受限的稳定机器键。</summary>
    /// <param name="element">包含机器键的对象。</param>
    /// <param name="propertyName">属性名。</param>
    /// <param name="value">读取到的机器键。</param>
    /// <returns>机器键符合命名边界时返回 <see langword="true"/>。</returns>
    private static bool TryReadStableKey(
        JsonElement element,
        string propertyName,
        out string value)
    {
        value = string.Empty;
        return element.TryGetProperty(propertyName, out var property) &&
               property.ValueKind == JsonValueKind.String &&
               IsStableKey(property.GetString(), out value);
    }

    /// <summary>读取有序且不重复的出口键数组。</summary>
    /// <param name="element">网关配置对象。</param>
    /// <param name="propertyName">数组属性名。</param>
    /// <param name="keys">读取到的键数组。</param>
    /// <returns>数组内所有键均有效且唯一时返回 <see langword="true"/>。</returns>
    private static bool TryReadKeyArray(
        JsonElement element,
        string propertyName,
        out IReadOnlyList<string> keys)
    {
        keys = [];
        if (!element.TryGetProperty(propertyName, out var property) ||
            property.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var parsed = new List<string>();
        var unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in property.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String ||
                !IsStableKey(item.GetString(), out var key) ||
                !unique.Add(key))
            {
                return false;
            }

            parsed.Add(key);
        }

        keys = parsed;
        return parsed.Count >= 2;
    }

    /// <summary>验证可选节点名称。</summary>
    /// <param name="config">网关配置对象。</param>
    /// <returns>名称缺失或属于非空短文本时返回 <see langword="true"/>。</returns>
    private static bool TryReadOptionalNodeName(JsonElement config)
    {
        if (!config.TryGetProperty("nodeName", out var nodeName))
        {
            return true;
        }

        return nodeName.ValueKind == JsonValueKind.String &&
               !string.IsNullOrWhiteSpace(nodeName.GetString()) &&
               nodeName.GetString()!.Length <= MaximumKeyLength;
    }

    /// <summary>拒绝闭合协议之外的任意扩展属性。</summary>
    /// <param name="element">待检查对象。</param>
    /// <param name="allowedProperties">允许出现的属性名。</param>
    /// <returns>对象全部属性均在白名单内时返回 <see langword="true"/>。</returns>
    private static bool HasOnlyProperties(JsonElement element, params string[] allowedProperties)
    {
        var allowed = new HashSet<string>(allowedProperties, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return element.EnumerateObject().All(property => allowed.Contains(property.Name) && seen.Add(property.Name));
    }

    /// <summary>验证机器键只使用 ASCII 字母、数字、下划线、短横线和点。</summary>
    /// <param name="candidate">候选机器键。</param>
    /// <param name="value">规范化后的原始键值。</param>
    /// <returns>候选值符合稳定标识符边界时返回 <see langword="true"/>。</returns>
    private static bool IsStableKey(string? candidate, out string value)
    {
        value = candidate ?? string.Empty;
        if (string.IsNullOrWhiteSpace(candidate) ||
            candidate.Length > MaximumKeyLength ||
            !IsAsciiLetter(candidate[0]))
        {
            return false;
        }

        foreach (var character in candidate.AsSpan(1))
        {
            if (!IsAsciiLetter(character) &&
                !char.IsAsciiDigit(character) &&
                character is not ('_' or '-' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>判断字符是否为 ASCII 字母。</summary>
    /// <param name="character">待检查字符。</param>
    /// <returns>字符属于 ASCII 字母时返回 <see langword="true"/>。</returns>
    private static bool IsAsciiLetter(char character) =>
        character is >= 'a' and <= 'z' or >= 'A' and <= 'Z';
}

/// <summary>表示已验证且按声明顺序求值的排他网关。</summary>
internal sealed record WorkflowExclusiveGatewayDefinition(
    IReadOnlyList<WorkflowExclusiveGatewayBranch> Branches,
    string DefaultNextNodeKey)
{
    /// <summary>按配置顺序选择第一个成立分支，否则选择默认分支。</summary>
    /// <param name="values">实例绑定且已通过表单协议校验的字段值。</param>
    /// <param name="selection">唯一的分支选择结果。</param>
    /// <returns>所有条件都可安全求值时返回 <see langword="true"/>。</returns>
    public bool TrySelectBranch(
        IReadOnlyDictionary<string, JsonElement> values,
        out WorkflowExclusiveGatewaySelection selection)
    {
        foreach (var branch in Branches)
        {
            if (!branch.Condition.TryEvaluate(values, out var matched))
            {
                selection = default!;
                return false;
            }

            if (matched)
            {
                selection = new WorkflowExclusiveGatewaySelection(branch.BranchKey, branch.NextNodeKey);
                return true;
            }
        }

        selection = new WorkflowExclusiveGatewaySelection("default", DefaultNextNodeKey);
        return true;
    }
}

/// <summary>表示排他网关中的一个有序条件分支。</summary>
/// <param name="BranchKey">稳定分支机器键。</param>
/// <param name="NextNodeKey">分支目标节点键。</param>
/// <param name="Condition">单字段闭合条件。</param>
internal sealed record WorkflowExclusiveGatewayBranch(
    string BranchKey,
    string NextNodeKey,
    WorkflowExclusiveGatewayCondition Condition);

/// <summary>表示排他网关最终选择的唯一出口。</summary>
/// <param name="BranchKey">命中的分支键；默认出口固定为 <c>default</c>。</param>
/// <param name="NextNodeKey">命中的目标节点键。</param>
internal sealed record WorkflowExclusiveGatewaySelection(string BranchKey, string NextNodeKey);

/// <summary>表示已绑定可选表单字段定义的单字段条件。</summary>
/// <param name="FieldKey">表单字段机器键。</param>
/// <param name="Operator">闭合比较操作符。</param>
/// <param name="ExpectedValue">非空值操作符使用的规范比较值。</param>
/// <param name="Field">发布期绑定的字段定义；结构校验阶段允许为空。</param>
internal sealed record WorkflowExclusiveGatewayCondition(
    string FieldKey,
    WorkflowExclusiveGatewayOperator Operator,
    JsonElement? ExpectedValue,
    WorkflowFormField? Field)
{
    public WorkflowInitiatorCondition? Initiator { get; init; }
    public IEnumerable<WorkflowInitiatorCondition> InitiatorLeaves() =>
        Initiator is { } leaf ? [leaf] : Conditions.SelectMany(child => child.InitiatorLeaves());

    public string? LogicalOperator { get; init; }
    public IReadOnlyList<WorkflowExclusiveGatewayCondition> Conditions { get; init; } = [];
    /// <summary>使用严格字段类型比较条件，禁止字符串与数字间隐式转换。</summary>
    /// <param name="values">实例绑定且已校验的字段值。</param>
    /// <param name="matched">条件是否成立。</param>
    /// <returns>条件已绑定字段协议且可安全求值时返回 <see langword="true"/>。</returns>
    public bool TryEvaluate(IReadOnlyDictionary<string, JsonElement> values, out bool matched)
    {
        matched = false;
        if (Initiator is { } initiator)
        {
            // 缺失身份不能当作“不属于”或走默认分支。
            if (initiator.Member is not { } member) return false;
            matched = Operator == WorkflowExclusiveGatewayOperator.In ? member : !member;
            return true;
        }
        if (LogicalOperator is "and" or "or")
        {
            matched = LogicalOperator == "and";
            foreach (var child in Conditions)
            {
                if (!child.TryEvaluate(values, out var childMatched)) return false;
                matched = LogicalOperator == "and" ? matched && childMatched : matched || childMatched;
            }
            return true;
        }
        if (Field is null)
        {
            return false;
        }

        var hasValue = values.TryGetValue(FieldKey, out var actualValue) &&
            actualValue.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);
        var isEmpty = !hasValue ||
            actualValue.ValueKind == JsonValueKind.String && string.IsNullOrEmpty(actualValue.GetString()) ||
            actualValue.ValueKind == JsonValueKind.Array && actualValue.GetArrayLength() == 0;
        if (Operator == WorkflowExclusiveGatewayOperator.IsEmpty)
        {
            matched = isEmpty;
            return true;
        }

        if (Operator == WorkflowExclusiveGatewayOperator.IsNotEmpty)
        {
            matched = !isEmpty;
            return true;
        }

        if (!hasValue || !WorkflowFormValueValidator.IsFieldValueValid(Field, actualValue))
        {
            return true;
        }

        if (Operator is WorkflowExclusiveGatewayOperator.In or WorkflowExclusiveGatewayOperator.NotIn)
        {
            var contains = ExpectedValue!.Value.EnumerateArray().Any(item => Compare(actualValue, item, Field) == 0);
            matched = Operator == WorkflowExclusiveGatewayOperator.In ? contains : !contains;
            return true;
        }
        if (Operator is WorkflowExclusiveGatewayOperator.ContainsAny or WorkflowExclusiveGatewayOperator.ContainsAll)
        {
            var actual = actualValue.EnumerateArray().Select(item => item.GetString()).ToHashSet(StringComparer.Ordinal);
            var expected = ExpectedValue!.Value.EnumerateArray().Select(item => item.GetString());
            matched = Operator == WorkflowExclusiveGatewayOperator.ContainsAll ? expected.All(actual.Contains) : expected.Any(actual.Contains);
            return true;
        }
        var comparison = Compare(actualValue, ExpectedValue!.Value, Field);
        if (comparison is null)
        {
            return false;
        }

        matched = Operator switch
        {
            WorkflowExclusiveGatewayOperator.Equals => comparison == 0,
            WorkflowExclusiveGatewayOperator.NotEquals => comparison != 0,
            WorkflowExclusiveGatewayOperator.GreaterThan => comparison > 0,
            WorkflowExclusiveGatewayOperator.GreaterThanOrEqual => comparison >= 0,
            WorkflowExclusiveGatewayOperator.LessThan => comparison < 0,
            WorkflowExclusiveGatewayOperator.LessThanOrEqual => comparison <= 0,
            _ => false,
        };
        return true;
    }

    /// <summary>同一字段上下界同时出现时，发布阶段按绑定类型排除倒置区间及空的单点区间。</summary>
    internal static bool IsValidRange(WorkflowExclusiveGatewayCondition first, WorkflowExclusiveGatewayCondition second)
    {
        if (first.Field is null || first.FieldKey != second.FieldKey) return true;
        var (lower, upper) = first.Operator is WorkflowExclusiveGatewayOperator.LessThan or WorkflowExclusiveGatewayOperator.LessThanOrEqual
            ? (second, first) : (first, second);
        if (lower.Operator is not (WorkflowExclusiveGatewayOperator.GreaterThan or WorkflowExclusiveGatewayOperator.GreaterThanOrEqual) ||
            upper.Operator is not (WorkflowExclusiveGatewayOperator.LessThan or WorkflowExclusiveGatewayOperator.LessThanOrEqual)) return true;
        var order = Compare(lower.ExpectedValue!.Value, upper.ExpectedValue!.Value, first.Field);
        return order < 0 || order == 0 && lower.Operator == WorkflowExclusiveGatewayOperator.GreaterThanOrEqual &&
            upper.Operator == WorkflowExclusiveGatewayOperator.LessThanOrEqual;
    }

    /// <summary>按字段协议转换为可排序值并比较。</summary>
    /// <param name="actual">实例字段值。</param>
    /// <param name="expected">网关配置中的期望值。</param>
    /// <param name="field">已绑定字段定义。</param>
    /// <returns>比较结果；类型无法无损解析时返回空。</returns>
    private static int? Compare(JsonElement actual, JsonElement expected, WorkflowFormField field) =>
        field.FieldTypeKey switch
        {
            "integer" when actual.TryGetInt64(out var actualInteger) && expected.TryGetInt64(out var expectedInteger) =>
                actualInteger.CompareTo(expectedInteger),
            "money" or "decimal" => CompareDecimal(actual, expected, field),
            "date" or "time" or "datetime" => CompareTemporal(actual, expected, field),
            "switch" when actual.ValueKind is JsonValueKind.True or JsonValueKind.False &&
                          expected.ValueKind is JsonValueKind.True or JsonValueKind.False =>
                actual.GetBoolean().CompareTo(expected.GetBoolean()),
            "text" or "textarea" or "radio" or "select"
                when actual.ValueKind == JsonValueKind.String && expected.ValueKind == JsonValueKind.String =>
                string.CompareOrdinal(actual.GetString(), expected.GetString()),
            _ => null,
        };

    /// <summary>比较规范十进制字符串。</summary>
    /// <param name="actual">实例字段值。</param>
    /// <param name="expected">条件期望值。</param>
    /// <param name="field">表单字段定义。</param>
    /// <returns>比较结果；约束或值无效时返回空。</returns>
    private static int? CompareDecimal(JsonElement actual, JsonElement expected, WorkflowFormField field)
    {
        if (actual.ValueKind != JsonValueKind.String ||
            expected.ValueKind != JsonValueKind.String ||
            !WorkflowFormFieldConstraints.TryReadDecimalScale(
                field,
                field.FieldTypeKey == "money" ? 4 : 28,
                out var scale) ||
            !WorkflowFormFieldConstraints.TryParseCanonicalDecimal(actual.GetString()!, scale, out var actualNumber) ||
            !WorkflowFormFieldConstraints.TryParseCanonicalDecimal(expected.GetString()!, scale, out var expectedNumber))
        {
            return null;
        }

        return actualNumber.CompareTo(expectedNumber);
    }

    /// <summary>比较规范日期、时间或带时区日期时间。</summary>
    /// <param name="actual">实例字段值。</param>
    /// <param name="expected">条件期望值。</param>
    /// <param name="field">表单字段定义。</param>
    /// <returns>比较结果；值无效时返回空。</returns>
    private static int? CompareTemporal(JsonElement actual, JsonElement expected, WorkflowFormField field)
    {
        if (actual.ValueKind != JsonValueKind.String ||
            expected.ValueKind != JsonValueKind.String ||
            !WorkflowFormFieldConstraints.TryParseCanonicalTemporal(
                field.FieldTypeKey,
                actual.GetString()!,
                out var actualValue) ||
            !WorkflowFormFieldConstraints.TryParseCanonicalTemporal(
                field.FieldTypeKey,
                expected.GetString()!,
                out var expectedValue))
        {
            return null;
        }

        return actualValue.CompareTo(expectedValue);
    }
}

/// <summary>定义排他网关允许的闭合比较操作符。</summary>
internal enum WorkflowExclusiveGatewayOperator
{
    /// <summary>未识别的操作符。</summary>
    Unknown = 0,

    /// <summary>严格相等。</summary>
    Equals = 1,

    /// <summary>严格不相等。</summary>
    NotEquals = 2,

    /// <summary>大于。</summary>
    GreaterThan = 3,

    /// <summary>大于或等于。</summary>
    GreaterThanOrEqual = 4,

    /// <summary>小于。</summary>
    LessThan = 5,

    /// <summary>小于或等于。</summary>
    LessThanOrEqual = 6,

    /// <summary>字段缺失、为空字符串或空数组。</summary>
    IsEmpty = 7,

    /// <summary>字段存在且不为空。</summary>
    IsNotEmpty = 8,
    /// <summary>标量属于已声明集合。</summary>
    In = 9,
    /// <summary>非空标量不属于已声明集合。</summary>
    NotIn = 10,
    /// <summary>多选字段包含至少一个候选值。</summary>
    ContainsAny = 11,
    /// <summary>多选字段包含全部候选值。</summary>
    ContainsAll = 12,
}
