using System.Text.Json;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>按目标字段和目标列声明映射，未选择的来源列不得越过流程边界。</summary>
internal sealed record WorkflowSubprocessColumns(IReadOnlyDictionary<string, string> Columns)
{
    public static bool TryRead(JsonElement policy, string name, IReadOnlyDictionary<string, string> fields,
        out IReadOnlyDictionary<string, WorkflowSubprocessColumns> maps)
    {
        var result = new Dictionary<string, WorkflowSubprocessColumns>(StringComparer.Ordinal);
        maps = result;
        if (!policy.TryGetProperty(name, out var tables)) return true;
        if (!WorkflowSubprocessPolicy.Unique(tables) || tables.EnumerateObject().Count() is 0 or > WorkflowSubprocessPolicy.MaximumMappings) return false;
        foreach (var table in tables.EnumerateObject())
        {
            if (!fields.ContainsKey(table.Name) || !WorkflowSubprocessPolicy.Map(tables, table.Name, out var columns) ||
                columns.Count is 0 or > WorkflowFormSubtableConstraints.MaximumColumns) return false;
            result.Add(table.Name, new(columns));
        }
        return true;
    }

    public bool Matches(WorkflowFormField source, WorkflowFormField target)
    {
        if (!WorkflowFormSubtableConstraints.TryRead(source, out _, out var from) ||
            !WorkflowFormSubtableConstraints.TryRead(target, out _, out var to)) return false;
        return to.Where(column => column.Required).All(column => Columns.ContainsKey(column.ColumnKey)) &&
            Columns.All(pair => to.Any(destination => destination.ColumnKey == pair.Key &&
                from.Any(origin => origin.ColumnKey == pair.Value && origin.FieldTypeKey == destination.FieldTypeKey &&
                    (!destination.Required || origin.Required))));
    }

    /// <summary>保留行序、缺失值和显式空值。调用方随后按目标表单复核行数与单元格约束。</summary>
    public bool TryProject(JsonElement source, out JsonElement result)
    {
        result = default;
        if (source.ValueKind == JsonValueKind.Null) { result = source; return true; }
        if (source.ValueKind != JsonValueKind.Array || source.GetArrayLength() > WorkflowFormSubtableConstraints.MaximumMaxRows ||
            source.EnumerateArray().Any(row => !WorkflowSubprocessPolicy.Unique(row))) return false;
        var ordered = Columns.OrderBy(item => item.Key, StringComparer.Ordinal).ToArray();
        var json = WorkflowJsonCanonicalizer.Compile(writer =>
        {
            writer.WriteStartArray();
            foreach (var row in source.EnumerateArray())
            {
                writer.WriteStartObject();
                foreach (var pair in ordered)
                {
                    if (!row.TryGetProperty(pair.Value, out var cell)) continue;
                    writer.WritePropertyName(pair.Key);
                    cell.WriteTo(writer);
                }
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }).CanonicalJson;
        using var document = JsonDocument.Parse(json);
        result = document.RootElement.Clone();
        return true;
    }
}
