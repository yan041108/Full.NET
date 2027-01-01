using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>多实例来源先固化为有界项；角色成员必须来自事务外受信目录，不能用请求中的任意用户数组替代。</summary>
internal sealed record WorkflowMultiInstancePolicy(string ModeKey, string SourceKey, int MaximumCount, int? FixedCount,
    string? FieldKey, IReadOnlyList<Guid>? RoleIds, string? ItemFieldKey, int RequiredPercentage, string EmptyModeKey,
    IReadOnlyDictionary<string, string> OutputReducers)
{
    internal const int MaximumItems = 32;
    public string? ItemTypeKey { get; init; }
    public string? ItemSourceFieldKey { get; init; }
    public bool IsUserSource => SourceKey == "role_members" || ItemTypeKey == "user";
    public string? MappedSource => ItemSourceFieldKey ?? (SourceKey == "collection_field" ? FieldKey : null);

    internal static bool IsIdentityField(WorkflowFormField? field) => field?.FieldTypeKey == "checkbox" &&
        WorkflowFormChoiceOptions.TryRead(field, out var options) && options.All(option =>
            Guid.TryParseExact(option, "D", out var id) && id != Guid.Empty && id.ToString("D") == option);

    private static bool SupportsCollection(WorkflowFormField field, string? type) => type switch
    {
        "user" or "department" => IsIdentityField(field),
        "image" or "file" => WorkflowFormAttachmentConstraints.TryRead(field, out _, out _, out var extensions) &&
            (type == "file" || extensions.All(extension => extension is "jpg" or "jpeg" or "png" or "webp" or "gif" or "bmp" or "avif")),
        _ => field.FieldTypeKey == "checkbox"
    };

    public static bool TryRead(JsonElement value, WorkflowFormSchema? parent, [NotNullWhen(true)] out WorkflowMultiInstancePolicy? policy)
    {
        policy = null;
        if (!WorkflowSubprocessPolicy.Unique(value) || value.EnumerateObject().Count() != 5 ||
            value.EnumerateObject().Any(item => item.Name is not ("modeKey" or "source" or "requiredPercentage" or "emptyModeKey" or "outputReducers")) ||
            !Text(value, "modeKey", out var mode) || mode is not ("serial" or "parallel") ||
            !Text(value, "emptyModeKey", out var empty) || empty is not ("reject" or "skip") ||
            !value.TryGetProperty("requiredPercentage", out var percentage) || percentage.ValueKind != JsonValueKind.Number || !percentage.TryGetInt32(out var required) || required is < 1 or > 100 ||
            !value.TryGetProperty("source", out var source) || !WorkflowSubprocessPolicy.Unique(source) || !Text(source, "kindKey", out var kind) ||
            !value.TryGetProperty("outputReducers", out var reducers) || !WorkflowSubprocessPolicy.Unique(reducers) || reducers.EnumerateObject().Count() > WorkflowSubprocessPolicy.MaximumMappings) return false;
        var output = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var reducer in reducers.EnumerateObject())
        {
            if (!WorkflowSubprocessPolicy.Key(reducer.Name) || reducer.Value.ValueKind != JsonValueKind.String ||
                reducer.Value.GetString() is not ("first" or "last" or "sum" or "min" or "max" or "all_true" or "any_true" or "append")) return false;
            output.Add(reducer.Name, reducer.Value.GetString()!);
        }
        int? count = null;
        string? field = null, itemField = null, itemType = null, itemSource = null;
        IReadOnlyList<Guid>? roleIds = null;
        var fields = parent?.Sections.SelectMany(section => section.Fields).ToDictionary(item => item.FieldKey, StringComparer.Ordinal);
        var fixedCount = kind == "fixed_count";
        if (!source.TryGetProperty(fixedCount ? "count" : "maximumCount", out var cap) ||
            cap.ValueKind != JsonValueKind.Number || !cap.TryGetInt32(out var maximum) || maximum is < 1 or > MaximumItems) return false;
        var expected = fixedCount ? 2 : 3;
        if (fixedCount) count = maximum;
        else if (kind is "number_field" or "collection_field")
        {
            if (!Text(source, "fieldKey", out field) || !WorkflowSubprocessPolicy.Key(field)) return false;
            if (kind == "collection_field" && source.TryGetProperty("itemTypeKey", out _))
            {
                if (!Text(source, "itemTypeKey", out itemType) || itemType is not ("user" or "department" or "image" or "file")) return false;
                expected++;
            }
            if (fields is not null && (!fields.TryGetValue(field!, out var selected) ||
                !(kind == "number_field" ? selected.FieldTypeKey == "integer" : SupportsCollection(selected, itemType)))) return false;
        }
        else if (kind == "role_members")
        {
            if (!source.TryGetProperty("roleIds", out var roles) || roles.ValueKind != JsonValueKind.Array || roles.GetArrayLength() is < 1 or > 5) return false;
            var ids = new List<Guid>();
            foreach (var role in roles.EnumerateArray())
            {
                if (role.ValueKind != JsonValueKind.String || !Guid.TryParseExact(role.GetString(), "D", out var id) ||
                    id == Guid.Empty || ids.Contains(id)) return false;
                ids.Add(id);
            }
            roleIds = ids;
        }
        else return false;
        if (source.TryGetProperty("itemFieldKey", out _))
        {
            if (!Text(source, "itemFieldKey", out itemField) || !WorkflowSubprocessPolicy.Key(itemField)) return false;
            expected++;
            if (source.TryGetProperty("itemSourceFieldKey", out _))
            {
                if (!Text(source, "itemSourceFieldKey", out itemSource) || !WorkflowSubprocessPolicy.Key(itemSource) ||
                    fields is not null && fields.GetValueOrDefault(itemSource!)?.FieldTypeKey is not ("checkbox" or "attachment")) return false;
                expected++;
            }
            else if (kind is "fixed_count" or "number_field") return false;
        }
        if (source.EnumerateObject().Count() != expected) return false;
        policy = new(mode!, kind!, maximum, count, field, roleIds, itemField, required, empty!, output)
            { ItemTypeKey = itemType, ItemSourceFieldKey = itemSource };
        return true;
    }

    public int RequiredSuccesses(int count) => count is > 0 and <= MaximumItems ? (count * RequiredPercentage + 99) / 100 : 0;

    public bool TryFreeze(IReadOnlyDictionary<string, JsonElement> input, IReadOnlyList<Guid>? trustedRoleMembers,
        out IReadOnlyList<WorkflowMultiInstanceSeed> items)
    {
        items = []; var values = new List<string>();
        if (SourceKey == "fixed_count") values.AddRange(Enumerable.Range(1, FixedCount!.Value).Select(number => number.ToString(CultureInfo.InvariantCulture)));
        else if (SourceKey == "number_field")
        {
            if (!input.TryGetValue(FieldKey!, out var amount) || amount.ValueKind != JsonValueKind.Number || !amount.TryGetInt32(out var count) || count < 0 || count > MaximumCount) return false;
            values.AddRange(Enumerable.Range(1, count).Select(number => number.ToString(CultureInfo.InvariantCulture)));
        }
        else if (SourceKey == "collection_field")
        {
            if (!input.TryGetValue(FieldKey!, out var collection) || collection.ValueKind != JsonValueKind.Array || collection.GetArrayLength() > MaximumCount) return false;
            if (ItemTypeKey is not null && !WorkflowIdentifierCollection.TryRead(collection, out _)) return false;
            var distinct = new HashSet<string>(StringComparer.Ordinal);
            foreach (var value in collection.EnumerateArray())
            {
                if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 and <= 512 } text || !distinct.Add(text)) return false;
                values.Add(value.GetRawText());
            }
        }
        else if (SourceKey == "role_members")
        {
            if (trustedRoleMembers is null || trustedRoleMembers.Count > MaximumCount || trustedRoleMembers.Any(id => id == Guid.Empty) || trustedRoleMembers.Distinct().Count() != trustedRoleMembers.Count) return false;
            values.AddRange(trustedRoleMembers.Select(id => id.ToString("D")).Order(StringComparer.Ordinal).Select(id => "\"" + id + "\""));
        }
        else return false;
        if (values.Count > MaximumCount || values.Count == 0 && EmptyModeKey != "skip") return false;
        // 独立单项映射按父值序号配对，先整体校验，禁止短集合部分启动或长集合静默丢项。
        if (ItemSourceFieldKey is { } key && (!input.TryGetValue(key, out var mapped) ||
            mapped.ValueKind != JsonValueKind.Array || mapped.GetArrayLength() != values.Count)) return false;
        items = values.Select((json, index) => new WorkflowMultiInstanceSeed("item-" + (index + 1).ToString("D4", CultureInfo.InvariantCulture), index + 1, json)).ToArray();
        return true;
    }
    private static bool Text(JsonElement value, string name, out string? text)
    { text = null; if (!value.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String) return false; text = property.GetString(); return text is not null; }
}

internal sealed record WorkflowMultiInstanceSeed(string ItemKey, int SequenceNo, string ValueJson);
