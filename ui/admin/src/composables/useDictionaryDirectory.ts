import { computed, reactive, ref, watch } from 'vue';
import { ElMessage, ElMessageBox } from 'element-plus';
import {
  isFullNetProblemDetails,
  type FullNetProblemDetails,
  type SettingsDictItem,
  type SettingsDictType
} from '@fullnet/client-contracts';
import * as hostApi from '../api/dict-types';
import * as tenantApi from '../api/tenant-dict-types';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { useArtClientPagination, useArtServerPagination } from '../framework/art-design/composables/useArtCrudTableLayout';
import { useAuthorizedViewScope } from './useAuthorizedViewScope';

interface TypeAppliedFilters {
  code: string;
  name: string;
  status: '' | 'active' | 'inactive';
}

interface ItemAppliedFilters {
  label: string;
  value: string;
  status: '' | 'active' | 'inactive';
}

const DICT_TYPE_CODE_PATTERN = /^[a-z][a-z0-9_-]{1,62}[a-z0-9]$/;

const hostActions = {
  createType: hostApi.createSettingsDictType,
  updateType: hostApi.updateSettingsDictType,
  disableType: hostApi.disableSettingsDictType,
  deleteType: hostApi.deleteSettingsDictType,
  createItem: hostApi.createSettingsDictItem,
  updateItem: hostApi.updateSettingsDictItem,
  disableItem: hostApi.disableSettingsDictItem,
  deleteItem: hostApi.deleteSettingsDictItem
};
const tenantActions = {
  createType: tenantApi.createSettingsTenantDictType,
  updateType: tenantApi.updateSettingsTenantDictType,
  disableType: tenantApi.disableSettingsTenantDictType,
  deleteType: tenantApi.deleteSettingsTenantDictType,
  createItem: tenantApi.createSettingsTenantDictItem,
  updateItem: tenantApi.updateSettingsTenantDictItem,
  disableItem: tenantApi.disableSettingsTenantDictItem,
  deleteItem: tenantApi.deleteSettingsTenantDictItem
};

// 排序字段按服务端 Int32 校验，不能截断小数或把指数文本当作整数前缀。
function validOrder(input: string): boolean {
  const value = Number(input);
  return /^-?\d+$/.test(input.trim()) && value >= -2147483648 && value <= 2147483647;
}

// 租户目录使用本地筛选，每页续读之前检查当前会话的取消信号。
async function readAll<T>(
  signal: AbortSignal,
  read: (page: number, size: number) => Promise<{ items: T[]; total: number }>
): Promise<T[]> {
  const size = 100;
  const first = await read(1, size);
  const rows = [...first.items];
  for (let page = 2; page <= Math.ceil(first.total / size); page++) {
    signal.throwIfAborted();
    const next = await read(page, size);
    rows.push(...next.items);
  }
  return rows;
}

/** 宿主与租户使用各自的接口和权限，共用主从选择、确认、编辑器与请求生命周期。 */
export function useDictionaryDirectory(mode: 'host' | 'tenant') {
  const session = useSessionStore();
  const { t } = useAdminI18n();
  const tenant = mode === 'tenant';
  const api = tenant ? tenantActions : hostActions;
  const permission = tenant ? 'settings.tenant_dict_types.' : 'settings.dict_types.';
  const canRead = computed(() => {
    const user = session.currentUser;
    if (session.switching || !user || !session.can(permission + 'read')) return false;
    return tenant
      ? !!user.tenantId && user.scope === 'tenant:' + user.tenantId.replaceAll('-', '').toLowerCase()
      : user.tenantId === null && user.scope === 'host';
  });
  const canCreate = computed(() => canRead.value && session.can(permission + 'create'));
  const canUpdate = computed(() => canRead.value && session.can(permission + 'update'));
  const canDisable = computed(() => canRead.value && session.can(permission + 'disable'));
  const canDelete = computed(() => canRead.value && session.can(permission + 'delete'));

  const allDictTypes = ref<SettingsDictType[]>([]);
  const allDictItems = ref<SettingsDictItem[]>([]);
  const loading = ref(false);
  const itemsLoading = ref(false);
  const changing = ref(false);
  const problem = ref<FullNetProblemDetails>();
  const typeSearchForm = ref<Record<string, string | undefined>>({});
  const itemSearchForm = ref<Record<string, string | undefined>>({});
  const typeAppliedFilters = ref<TypeAppliedFilters>({ code: '', name: '', status: '' });
  const itemAppliedFilters = ref<ItemAppliedFilters>({ label: '', value: '', status: '' });
  const selectedType = ref<SettingsDictType>();
  const typeEditorOpen = ref(false);
  const itemEditorOpen = ref(false);
  const typeEditorMode = ref<'create' | 'edit'>('create');
  const itemEditorMode = ref<'create' | 'edit'>('create');
  const editingDictType = ref<SettingsDictType | null>(null);
  const editingDictItem = ref<SettingsDictItem | null>(null);
  const typeEditorForm = reactive({
    code: '',
    name: '',
    description: '',
    displayOrder: '0'
  });
  const itemEditorForm = reactive({
    label: '',
    value: '',
    color: '',
    displayOrder: '0'
  });
  const typeFieldErrors = reactive({
    code: '',
    name: '',
    displayOrder: ''
  });
  const itemFieldErrors = reactive({
    label: '',
    value: '',
    displayOrder: ''
  });
  const busy = computed(() => changing.value || loading.value || itemsLoading.value);

  const filteredDictTypes = computed(() => {
    let rows = allDictTypes.value;
    const filters = typeAppliedFilters.value;

    if (filters.code.trim()) {
      const keyword = filters.code.trim().toLowerCase();
      rows = rows.filter(dictType => dictType.code.toLowerCase().includes(keyword));
    }

    if (filters.name.trim()) {
      const keyword = filters.name.trim().toLowerCase();
      rows = rows.filter(dictType => dictType.name.toLowerCase().includes(keyword));
    }

    if (filters.status === 'active') {
      rows = rows.filter(dictType => dictType.isActive);
    } else if (filters.status === 'inactive') {
      rows = rows.filter(dictType => !dictType.isActive);
    }

    return rows;
  });

  const filteredDictItems = computed(() => {
    let rows = allDictItems.value;
    const filters = itemAppliedFilters.value;

    if (filters.label.trim()) {
      const keyword = filters.label.trim().toLowerCase();
      rows = rows.filter(item => item.label.toLowerCase().includes(keyword));
    }

    if (filters.value.trim()) {
      const keyword = filters.value.trim().toLowerCase();
      rows = rows.filter(item => item.value.toLowerCase().includes(keyword));
    }

    if (filters.status === 'active') {
      rows = rows.filter(item => item.isActive);
    } else if (filters.status === 'inactive') {
      rows = rows.filter(item => !item.isActive);
    }

    return rows;
  });

  const types = tenant ? useArtClientPagination(filteredDictTypes) : useArtServerPagination(allDictTypes, load);
  const items = tenant ? useArtClientPagination(filteredDictItems) : useArtServerPagination(allDictItems, async () => {
    if (selectedType.value) await loadItems(selectedType.value.id);
  });
  const { page: typePage, pageSize: typePageSize, total: typeTotal, pagedItems: pagedDictTypes, resetPage: resetTypePage } = types;
  const { page: itemPage, pageSize: itemPageSize, total: itemTotal, pagedItems: pagedDictItems, resetPage: resetItemPage } = items;

  const scope = useAuthorizedViewScope(session, resetDirectory, load);
  type Request = NonNullable<ReturnType<typeof scope.begin>>;
  let typeRequest: Request | undefined;
  let itemRequest: Request | undefined;

  watch(() => session.switching, switching => {
    scope.invalidate();
    if (!switching) void load();
  }, { flush: 'sync' });

  function resetDirectory(): void {
    loading.value = itemsLoading.value = changing.value = false;
    typeRequest = itemRequest = undefined;
    problem.value = undefined;
    typeEditorOpen.value = itemEditorOpen.value = false;
    editingDictType.value = null;
    editingDictItem.value = null;
    Object.assign(typeEditorForm, { code: '', name: '', description: '', displayOrder: '0' });
    Object.assign(itemEditorForm, { label: '', value: '', color: '', displayOrder: '0' });
    clearTypeFieldErrors();
    clearItemFieldErrors();
    allDictTypes.value = [];
    typeSearchForm.value = {};
    typeAppliedFilters.value = { code: '', name: '', status: '' };
    typePage.value = 1;
    typeTotal.value = 0;
    closeItems();
  }

  async function load(): Promise<void> {
    if (!canRead.value) return;
    const request = scope.begin(permission + 'read');
    if (!request) return;
    typeRequest?.cancel();
    typeRequest = request;
    loading.value = true;
    problem.value = undefined;
    try {
      if (tenant) {
        const rows = await readAll(request.signal, (page, size) =>
          tenantApi.listSettingsTenantDictTypes(page, size, request.signal));
        if (!request.current()) return;
        allDictTypes.value = rows;
      } else {
        const result = await hostApi.listSettingsDictTypes(typePage.value, typePageSize.value, request.signal, typeAppliedFilters.value);
        if (!request.current()) return;
        allDictTypes.value = result.items;
        typeTotal.value = result.total;
      }
      if (selectedType.value) {
        const selected = allDictTypes.value.find(row => row.id === selectedType.value?.id);
        if (!selected) closeItems();
        else {
          selectedType.value = selected;
          await loadItems(selected.id);
        }
      }
    } catch (error) {
      if (request.current()) {
        allDictTypes.value = [];
        closeItems();
        problem.value = toProblem(error, 'dictTypes.loadFailed');
      }
    } finally {
      if (typeRequest === request) {
        typeRequest = undefined;
        loading.value = false;
      }
      request.finish();
    }
  }

  async function loadItems(dictTypeId: string): Promise<void> {
    if (!canRead.value || selectedType.value?.id !== dictTypeId) return;
    const request = scope.begin(permission + 'read');
    if (!request) return;
    itemRequest?.cancel();
    itemRequest = request;
    itemsLoading.value = true;
    problem.value = undefined;
    try {
      const result = tenant
        ? { total: 0, items: await readAll(request.signal, (page, size) =>
            tenantApi.listSettingsTenantDictItems(dictTypeId, page, size, request.signal)) }
        : await hostApi.listSettingsDictItems(dictTypeId, itemPage.value, itemPageSize.value, request.signal, itemAppliedFilters.value);
      if (!request.current() || dictTypeId !== selectedType.value?.id) return;
      if (result.items.some(row => row.dictTypeId !== dictTypeId)) throw new Error('client.invalid_settings_dict_item_page');
      allDictItems.value = result.items;
      if (!tenant) itemTotal.value = result.total;
    } catch (error) {
      if (request.current()) {
        allDictItems.value = [];
        problem.value = toProblem(error, 'dictItems.loadFailed');
      }
    } finally {
      if (itemRequest === request) {
        itemRequest = undefined;
        itemsLoading.value = false;
      }
      request.finish();
    }
  }

  function handleTypeSearch(params: Record<string, string | undefined>): void {
    typeAppliedFilters.value = {
      code: params.code ?? '',
      name: params.name ?? '',
      status: (params.status as TypeAppliedFilters['status']) ?? ''
    };
    resetTypePage();
  }

  function resetTypeSearch(): void {
    typeAppliedFilters.value = { code: '', name: '', status: '' };
    resetTypePage();
  }

  function handleItemSearch(params: Record<string, string | undefined>): void {
    itemAppliedFilters.value = {
      label: params.label ?? '',
      value: params.value ?? '',
      status: (params.status as ItemAppliedFilters['status']) ?? ''
    };
    resetItemPage();
  }

  function resetItemSearch(): void {
    itemAppliedFilters.value = { label: '', value: '', status: '' };
    resetItemPage();
  }

  // 表格行点击和“字典项”按钮可能来自同一点击，宿主分页重置本身也会触发查询。
  function openItems(dictType: SettingsDictType): void {
    if (!canRead.value || changing.value || loading.value || itemEditorOpen.value || typeEditorOpen.value
      || !allDictTypes.value.includes(dictType) || (itemsLoading.value && selectedType.value === dictType)) return;
    itemRequest?.cancel();
    allDictItems.value = [];
    selectedType.value = dictType;
    itemSearchForm.value = {};
    resetItemSearch();
    if (tenant) void loadItems(dictType.id);
  }

  function closeItems(): void {
    itemRequest?.cancel();
    itemRequest = undefined;
    itemsLoading.value = false;
    itemEditorOpen.value = false;
    editingDictItem.value = null;
    selectedType.value = undefined;
    allDictItems.value = [];
    itemSearchForm.value = {};
    itemAppliedFilters.value = { label: '', value: '', status: '' };
    itemPage.value = 1;
    itemTotal.value = 0;
  }

  function currentItem(item: SettingsDictItem): boolean {
    return item.dictTypeId === selectedType.value?.id && allDictItems.value.includes(item);
  }

  function normalizeDictTypeCode(value: string): string {
    return value.trim().toLowerCase().replace(/\s+/g, '_');
  }

  function normalizeDictItemValue(value: string): string {
    return value.trim().toLowerCase();
  }

  function clearTypeFieldErrors(): void {
    typeFieldErrors.code = '';
    typeFieldErrors.name = '';
    typeFieldErrors.displayOrder = '';
  }

  function clearItemFieldErrors(): void {
    itemFieldErrors.label = '';
    itemFieldErrors.value = '';
    itemFieldErrors.displayOrder = '';
  }

  function validateTypeCode(): string {
    if (typeEditorMode.value !== 'create') {
      return '';
    }
    const code = normalizeDictTypeCode(typeEditorForm.code);
    if (!code) {
      return t('dictTypes.codeRequired');
    }
    if (!DICT_TYPE_CODE_PATTERN.test(code)) {
      return t('dictTypes.codeInvalid');
    }
    return '';
  }

  function validateTypeName(): string {
    const name = typeEditorForm.name.trim();
    if (!name) {
      return t('dictTypes.nameRequired');
    }
    if (name.length > 128) {
      return t('dictTypes.nameInvalid');
    }
    return '';
  }

  function validateTypeDisplayOrder(): string {
    if (!validOrder(typeEditorForm.displayOrder)) {
      return t('dictTypes.displayOrderInvalid');
    }
    return '';
  }

  function validateItemLabel(): string {
    const label = itemEditorForm.label.trim();
    if (!label) {
      return t('dictItems.labelRequired');
    }
    if (label.length > 128) {
      return t('dictItems.labelInvalid');
    }
    return '';
  }

  function validateItemValue(): string {
    if (itemEditorMode.value !== 'create') {
      return '';
    }
    const value = normalizeDictItemValue(itemEditorForm.value);
    if (!value) {
      return t('dictItems.valueRequired');
    }
    if (!/^[a-z][a-z0-9_-]{0,126}[a-z0-9]$/.test(value)) return t('dictItems.valueInvalid');
    return '';
  }

  function validateItemDisplayOrder(): string {
    if (!validOrder(itemEditorForm.displayOrder)) {
      return t('dictItems.displayOrderInvalid');
    }
    return '';
  }

  function applyTypeFieldErrors(): boolean {
    typeFieldErrors.code = validateTypeCode();
    typeFieldErrors.name = validateTypeName();
    typeFieldErrors.displayOrder = validateTypeDisplayOrder();
    return !typeFieldErrors.code && !typeFieldErrors.name && !typeFieldErrors.displayOrder;
  }

  function applyItemFieldErrors(): boolean {
    itemFieldErrors.label = validateItemLabel();
    itemFieldErrors.value = validateItemValue();
    itemFieldErrors.displayOrder = validateItemDisplayOrder();
    return !itemFieldErrors.label && !itemFieldErrors.value && !itemFieldErrors.displayOrder;
  }

  function openTypeCreate(): void {
    if (!canCreate.value || busy.value) return;
    problem.value = undefined;
    typeEditorMode.value = 'create';
    editingDictType.value = null;
    typeEditorForm.code = '';
    typeEditorForm.name = '';
    typeEditorForm.description = '';
    typeEditorForm.displayOrder = '0';
    clearTypeFieldErrors();
    typeEditorOpen.value = true;
  }

  function openTypeEdit(dictType: SettingsDictType): void {
    if (!canUpdate.value || busy.value || !dictType.isActive || !allDictTypes.value.includes(dictType)) {
      return;
    }
    problem.value = undefined;
    typeEditorMode.value = 'edit';
    editingDictType.value = dictType;
    typeEditorForm.code = dictType.code;
    typeEditorForm.name = dictType.name;
    typeEditorForm.description = dictType.description ?? '';
    typeEditorForm.displayOrder = String(dictType.displayOrder);
    clearTypeFieldErrors();
    typeEditorOpen.value = true;
  }

  function onTypeCodeBlur(): void {
    if (typeEditorMode.value !== 'create') {
      return;
    }
    typeEditorForm.code = normalizeDictTypeCode(typeEditorForm.code);
    typeFieldErrors.code = validateTypeCode();
  }

  function openItemCreate(): void {
    if (!selectedType.value || !canCreate.value || busy.value) {
      return;
    }
    problem.value = undefined;
    itemEditorMode.value = 'create';
    editingDictItem.value = null;
    itemEditorForm.label = '';
    itemEditorForm.value = '';
    itemEditorForm.color = '';
    itemEditorForm.displayOrder = '0';
    clearItemFieldErrors();
    itemEditorOpen.value = true;
  }

  function openItemEdit(item: SettingsDictItem): void {
    if (!canUpdate.value || busy.value || !item.isActive || !currentItem(item)) {
      return;
    }
    problem.value = undefined;
    itemEditorMode.value = 'edit';
    editingDictItem.value = item;
    itemEditorForm.label = item.label;
    itemEditorForm.value = item.value;
    itemEditorForm.color = item.color ?? '';
    itemEditorForm.displayOrder = String(item.displayOrder);
    clearItemFieldErrors();
    itemEditorOpen.value = true;
  }

  // 确认框打开前即锁定操作。取消请求只能阻止旧会话继续提交或回写，不能撤销服务端已受理的变更。
  async function change(
    action: 'create' | 'update' | 'disable' | 'delete',
    target: 'dictTypes' | 'dictItems',
    write: (request: Request) => Promise<void>
  ): Promise<void> {
    if (busy.value || !canRead.value) return;
    const request = scope.begin(permission + action);
    if (!request) return;
    changing.value = true;
    problem.value = undefined;
    try {
      await write(request);
    } catch (error) {
      if (request.current() && error !== 'cancel' && error !== 'close') {
        problem.value = toProblem(error, target === 'dictTypes' ? 'dictTypes.operationFailed' : 'dictItems.operationFailed');
      }
    } finally {
      if (request.current()) changing.value = false;
      request.finish();
    }
  }

  async function submitTypeEditor(): Promise<void> {
    if (!typeEditorOpen.value || busy.value) return;
    const type = editingDictType.value;
    if (typeEditorMode.value === 'edit' && !type) return;
    if (!type) typeEditorForm.code = normalizeDictTypeCode(typeEditorForm.code);
    typeEditorForm.name = typeEditorForm.name.trim();
    if (!applyTypeFieldErrors()) return;
    await change(type ? 'update' : 'create', 'dictTypes', async request => {
      const { code, name, description, displayOrder } = typeEditorForm;
      const saved = type
        ? await api.updateType(type.id, name, description.trim() || null, Number(displayOrder), type.version, request.signal)
        : await api.createType(code, name, description.trim() || null, Number(displayOrder), request.signal);
      if (!request.current()) return;
      if (type ? saved.id !== type.id : saved.code !== code) throw new Error('client.invalid_settings_dict_type');
      typeEditorOpen.value = false;
      ElMessage.success(t(type ? 'dictTypes.updateSuccess' : 'dictTypes.createSuccess'));
      await load();
    });
  }

  async function submitItemEditor(): Promise<void> {
    const type = selectedType.value;
    const item = editingDictItem.value;
    if (!itemEditorOpen.value || busy.value || !type) return;
    if (itemEditorMode.value === 'edit' && (!item || item.dictTypeId !== type.id)) return;
    if (!item) itemEditorForm.value = normalizeDictItemValue(itemEditorForm.value);
    itemEditorForm.label = itemEditorForm.label.trim();
    if (!applyItemFieldErrors()) return;
    await change(item ? 'update' : 'create', 'dictItems', async request => {
      const { label, value, color, displayOrder } = itemEditorForm;
      const saved = item
        ? await api.updateItem(item.id, label, color.trim() || null, Number(displayOrder), item.version, request.signal)
        : await api.createItem(type.id, label, value, color.trim() || null, Number(displayOrder), request.signal);
      if (!request.current() || selectedType.value?.id !== type.id) return;
      if (saved.dictTypeId !== type.id || (item ? saved.id !== item.id : saved.value !== value)) {
        throw new Error('client.invalid_settings_dict_item');
      }
      itemEditorOpen.value = false;
      ElMessage.success(t(item ? 'dictItems.updateSuccess' : 'dictItems.createSuccess'));
      await loadItems(type.id);
    });
  }

  async function confirmChange(title: string, message: string): Promise<void> {
    await ElMessageBox.confirm(message, title, {
      type: 'warning',
      confirmButtonText: title,
      cancelButtonText: t('users.cancel')
    });
  }

  async function changeType(type: SettingsDictType, action: 'disable' | 'delete'): Promise<void> {
    const disable = action === 'disable';
    if (type.isActive !== disable || !allDictTypes.value.includes(type)) return;
    await change(action, 'dictTypes', async request => {
      await confirmChange(
        t(disable ? 'dictTypes.disable' : 'dictTypes.delete'),
        t(disable ? 'dictTypes.confirmDisable' : 'dictTypes.confirmDelete', { name: type.code })
      );
      if (!request.current() || !allDictTypes.value.includes(type)) return;
      if (disable) await api.disableType(type.id, request.signal);
      else await api.deleteType(type.id, type.version, request.signal);
      if (!request.current()) return;
      ElMessage.success(t(disable ? 'dictTypes.disableSuccess' : 'dictTypes.deleteSuccess'));
      if (selectedType.value?.id === type.id) closeItems();
      await load();
    });
  }

  async function changeItem(item: SettingsDictItem, action: 'disable' | 'delete'): Promise<void> {
    const disable = action === 'disable';
    if (item.isActive !== disable || !currentItem(item)) return;
    await change(action, 'dictItems', async request => {
      await confirmChange(
        t(disable ? 'dictItems.disable' : 'dictItems.delete'),
        t(disable ? 'dictItems.confirmDisable' : 'dictItems.confirmDelete', { name: item.value })
      );
      if (!request.current() || !currentItem(item)) return;
      if (disable) await api.disableItem(item.id, request.signal);
      else await api.deleteItem(item.id, item.version, request.signal);
      if (!request.current() || selectedType.value?.id !== item.dictTypeId) return;
      ElMessage.success(t(disable ? 'dictItems.disableSuccess' : 'dictItems.deleteSuccess'));
      await loadItems(item.dictTypeId);
    });
  }

  function toProblem(
    error: unknown,
    fallbackKey:
      | 'dictTypes.loadFailed'
      | 'dictTypes.operationFailed'
      | 'dictItems.loadFailed'
      | 'dictItems.operationFailed'
  ): FullNetProblemDetails {
    return isFullNetProblemDetails(error)
      ? error
      : {
          status: 500,
          code: 'client.settings_dict_type_failed',
          title: t(fallbackKey)
        };
  }

  return {
    canRead, canCreate, canUpdate, canDisable, canDelete, loading, itemsLoading, changing, busy, problem,
    selectedType, load, loadItems, openItems, closeItems, changeType, changeItem,
    typePage, typePageSize, typeTotal, pagedDictTypes, typeSearchForm, handleTypeSearch, resetTypeSearch,
    itemPage, itemPageSize, itemTotal, pagedDictItems, itemSearchForm, handleItemSearch, resetItemSearch,
    typeEditorOpen, typeEditorMode, typeEditorForm, typeFieldErrors, openTypeCreate, openTypeEdit, submitTypeEditor,
    itemEditorOpen, itemEditorMode, itemEditorForm, itemFieldErrors, openItemCreate, openItemEdit, submitItemEditor,
    onTypeCodeBlur, validateTypeCode, validateTypeName, validateTypeDisplayOrder,
    validateItemLabel, validateItemValue, validateItemDisplayOrder
  };
}
