import type { WorkflowFormField } from '@fullnet/client-contracts';
import type { WorkflowSubprocessColumns } from './workflow-subprocess';

function columns(field: WorkflowFormField) {
  const values = field.constraints.columns;
  if (!Array.isArray(values)) return [];
  return values.flatMap(value => {
    if (!value || typeof value !== 'object' || Array.isArray(value) ||
        typeof value.columnKey !== 'string' || typeof value.fieldTypeKey !== 'string') return [];
    return [{ key: value.columnKey, type: value.fieldTypeKey, required: value.required === true }];
  });
}

/** 同名列默认配对。手动选择后只投影已列出的单元格，不能把被清除的可选列重新补回。 */
export function subprocessTables(targets: readonly WorkflowFormField[], sources: readonly WorkflowFormField[],
  fields: Record<string, string>, configured: WorkflowSubprocessColumns) {
  return targets.flatMap(target => {
    const source = sources.find(item => item.fieldKey === fields[target.fieldKey]);
    if (target.fieldTypeKey !== 'subtable' || source?.fieldTypeKey !== 'subtable') return [];
    const from = columns(source);
    const mapping = configured[target.fieldKey];
    const rows = columns(target).map(column => {
      const options = from.filter(item => item.type === column.type && (!column.required || item.required));
      const selected = mapping ? mapping[column.key] : options.find(item => item.key === column.key)?.key;
      return { ...column, options, selected };
    });
    const selected = Object.fromEntries(rows.filter(row => row.selected).map(row => [row.key, row.selected!]));
    const valid = Object.keys(selected).length > 0 && rows.every(row =>
      row.selected ? row.options.some(item => item.key === row.selected) : !row.required) &&
      Object.keys(mapping ?? {}).every(key => rows.some(row => row.key === key));
    const implicit = mapping === undefined && rows.length === from.length && rows.every(row => row.selected === row.key);
    return [{ key: target.fieldKey, source: source.fieldKey, rows, selected, valid, implicit }];
  });
}

export function subprocessColumnMappings(tables: ReturnType<typeof subprocessTables>, configured: WorkflowSubprocessColumns) {
  if (tables.some(table => !table.valid) || Object.keys(configured).some(key => !tables.some(table => table.key === key))) return null;
  const mapped = tables.filter(table => !table.implicit);
  return mapped.length ? Object.fromEntries(mapped.map(table => [table.key, table.selected])) : undefined;
}
