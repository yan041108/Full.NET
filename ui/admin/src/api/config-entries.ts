import {
  settingsBatchDeleteHostConfigEntries,
  settingsBatchUpdateHostConfigEntryValues,
  settingsCreateHostConfigEntry,
  settingsDeleteHostConfigEntry,
  settingsDisableHostConfigEntry,
  settingsListAllHostConfigEntries,
  settingsListHostConfigEntries,
  settingsListHostConfigEntryGroups,
  settingsUpdateHostConfigEntry,
  type ConfigValueUpdate,
  type SettingsConfigEntry,
  type SettingsConfigEntryPage,
  type SettingsConfigValueKind
} from '@fullnet/client-contracts';
import { http } from './http';

/** 密钥只返回是否已设置。服务端误回传原文时拒绝整份结果，避免把它交给表格或编辑器。 */
function validEntry(entry: SettingsConfigEntry): boolean {
  return entry.version > 0 && !!entry.configKey.trim()
    && (entry.valueKind === 'secret' ? entry.value === '' : entry.hasValue === (entry.value.length > 0));
}

function checkDirectory(items: SettingsConfigEntry[]): void {
  if (!items.every(validEntry) || new Set(items.map(entry => entry.id.toLowerCase())).size !== items.length) {
    throw new Error('client.invalid_config_directory');
  }
}

/** 写入事务内读回同一项，值由服务端按类型规整，密钥只核对存在标志。 */
function checkSaved(entry: SettingsConfigEntry, body: {
  displayName: string; groupName: string | null; description: string | null; displayOrder: number; value: string;
}, version: number): void {
  if (!validEntry(entry) || entry.version !== version || !entry.isActive
    || entry.displayName !== body.displayName.trim() || entry.displayOrder !== body.displayOrder
    || entry.description !== body.description || entry.groupName !== body.groupName
    || entry.hasValue !== !!body.value.trim()
    || (['string', 'json'].includes(entry.valueKind) && entry.value !== body.value.trim())) {
    throw new Error('client.invalid_config_write_result');
  }
}

/** 分页查询配置项列表。 */
export async function listSettingsConfigEntries(
  page = 1,
  pageSize = 20,
  signal?: AbortSignal,
  filters: { configKey?: string; displayName?: string; groupName?: string; status?: string } = {}
): Promise<SettingsConfigEntryPage> {
  const result = await settingsListHostConfigEntries(http, { page, pageSize, ...filters }, signal);
  checkDirectory(result.items);
  if (result.page !== Math.max(1, page) || result.pageSize !== Math.min(100, Math.max(1, pageSize))
    || result.total < 0 || result.items.length > result.pageSize) {
    throw new Error('client.invalid_config_directory');
  }
  return result;
}

/** 全量配置项列表（不分页），对应 Admin.NET queryConfigList 全量场景。 */
export async function listAllSettingsConfigEntries(
  signal?: AbortSignal
): Promise<SettingsConfigEntry[]> {
  const items = await settingsListAllHostConfigEntries(http, {}, signal);
  checkDirectory(items);
  return items;
}

/** 查询已使用的配置分组去重列表，对应 Admin.NET 配置分组下拉。 */
export async function listSettingsConfigGroups(signal?: AbortSignal): Promise<string[]> {
  return settingsListHostConfigEntryGroups(http, {}, signal);
}

/** 创建配置项，并把可选描述与分组名里的空白规整为 null。 */
export async function createSettingsConfigEntry(
  configKey: string,
  displayName: string,
  description: string | null,
  valueKind: SettingsConfigValueKind,
  value: string,
  displayOrder: number,
  groupName?: string | null,
  signal?: AbortSignal
): Promise<SettingsConfigEntry> {
  const body = {
    configKey, displayName, description: description?.trim() || null, groupName: groupName?.trim() || null,
    valueKind, value, displayOrder
  };
  const entry = await settingsCreateHostConfigEntry(http, { body }, signal);
  if (entry.configKey !== configKey.trim().toLowerCase() || entry.valueKind !== valueKind) {
    throw new Error('client.invalid_config_write_result');
  }
  checkSaved(entry, body, 1);
  return entry;
}

/** 更新配置项，并携带版本号维持乐观并发。 */
export async function updateSettingsConfigEntry(
  original: Pick<SettingsConfigEntry, 'id' | 'configKey' | 'valueKind' | 'version'>,
  displayName: string,
  description: string | null,
  value: string,
  displayOrder: number,
  groupName?: string | null,
  signal?: AbortSignal
): Promise<SettingsConfigEntry> {
  const { id, configKey, valueKind, version } = original;
  const body = {
    displayName, description: description?.trim() || null, groupName: groupName?.trim() || null,
    value, displayOrder, version
  };
  const entry = await settingsUpdateHostConfigEntry(http, { configEntryId: id, body }, signal);
  if (entry.id.toLowerCase() !== id.toLowerCase() || entry.configKey !== configKey || entry.valueKind !== valueKind) {
    throw new Error('client.invalid_config_write_result');
  }
  checkSaved(entry, body, version + 1);
  return entry;
}

/** 禁用配置项。 */
export async function disableSettingsConfigEntry(
  id: string,
  signal?: AbortSignal
): Promise<SettingsConfigEntry> {
  const entry = await settingsDisableHostConfigEntry(http, { configEntryId: id }, signal);
  // 已禁用项可幂等返回，不能强制其版本再次递增。
  if (!validEntry(entry) || entry.id.toLowerCase() !== id.toLowerCase() || entry.isActive) {
    throw new Error('client.invalid_config_write_result');
  }
  return entry;
}

/** 硬删除已禁用的配置项，携带乐观锁版本用于并发控制。 */
export async function deleteSettingsConfigEntry(
  id: string,
  version: number,
  signal?: AbortSignal
): Promise<void> {
  await settingsDeleteHostConfigEntry(
    http,
    { configEntryId: id, body: { version } },
    signal
  );
}

/** 批量硬删除已禁用的配置项；仅删除 IsActive=0 的项，任一未禁用则整体拒绝。 */
export async function batchDeleteSettingsConfigEntries(
  ids: string[],
  signal?: AbortSignal
): Promise<void> {
  await settingsBatchDeleteHostConfigEntries(http, { body: { ids } }, signal);
}

/** 批量更新配置项值，按 ConfigKey 定位并校验值类型后更新。 */
export async function batchUpdateConfigValues(
  updates: ConfigValueUpdate[],
  signal?: AbortSignal
): Promise<void> {
  await settingsBatchUpdateHostConfigEntryValues(
    http,
    { body: { updates } },
    signal
  );
}

/** 导出配置项、分页、值更新与值类型模型，供配置页、批量保存流程与类型选择器共享同一契约。 */
export type {
  ConfigValueUpdate,
  SettingsConfigEntry,
  SettingsConfigEntryPage,
  SettingsConfigValueKind
};
