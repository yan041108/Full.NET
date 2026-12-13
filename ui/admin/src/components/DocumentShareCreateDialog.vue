<script setup lang="ts">
import { computed, onActivated, onBeforeUnmount, onDeactivated, onMounted, reactive, ref, watch } from 'vue';
import { ElAlert, ElButton, ElForm, ElFormItem, ElInput, ElOption, ElSelect, ElTable, ElTableColumn } from 'element-plus';
import { shareIntentStore, type ShareIntent } from '../utils/documentShareRequests';
import { isShareCandidate, maxShareDocuments, validSharePassword } from '../utils/documentShareCreation';
import { isFullNetProblemDetails, type HostDocumentItemResponse, type HostDocumentShareResponse } from '@fullnet/client-contracts';
import ArtFormDialog from '../framework/art-design/components/ArtFormDialog.vue';
import { showError, showSuccess, showWarning } from '../feedback/fullNetMessage';
import { useAdminI18n } from '../i18n/adminI18n';
import { listDocumentItems } from '../api/host-document-items';
import { batchCreateDocumentShares, createDocumentShare } from '../api/document-shares';
import { useSessionStore } from '../auth/session';
import { useAuthorizedViewScope } from '../composables/useAuthorizedViewScope';
import { buildDocumentShareUrl } from '../utils/documentShareUrl';

defineOptions({ name: 'DocumentShareCreateDialog' });

const props = defineProps<{
  open: boolean;
  /** 分享列表与文档库分别使用自己的父页面读取权限。 */
  parentReadPermission?: 'document.host_shares.read' | 'document.host_documents.read';
  /** 从 Host 文档库带入时锁定文档，无需手输 ID。 */
  presetDocument?: HostDocumentItemResponse | null;
  /** 批量分享时传入多个文档；优先于 presetDocument。 */
  presetDocuments?: HostDocumentItemResponse[] | null;
}>();

const emit = defineEmits<{
  'update:open': [value: boolean];
  created: [share: HostDocumentShareResponse, shareUrl: string];
  batchCreated: [succeededCount: number, total: number];
  viewShares: [];
}>();

const { t } = useAdminI18n();
const session = useSessionStore();
const viewActive = ref(false);
onMounted(() => { viewActive.value = true; }); onActivated(() => { viewActive.value = true; });
onDeactivated(() => { viewActive.value = false; }); onBeforeUnmount(() => { viewActive.value = false; });
const sessionBlocked = computed(() => session.switching || !!session.currentUser?.passwordChangeRequired);
const canCreate = computed(() => viewActive.value && !sessionBlocked.value && session.currentUser?.scope === 'host' && session.currentUser.tenantId === null
  && session.can(props.parentReadPermission ?? 'document.host_shares.read')
  && session.can('document.host_shares.create'));
const accepting = ref(false);
let initialized = false;
const saving = ref(false);
const documentOptions = ref<HostDocumentItemResponse[]>([]);
const optionsLoading = ref(false);
const optionsFailed = ref(false);
const nextPage = ref<number | null>(1);
const canBrowse = computed(() => session.can('document.host_documents.read'));
// 刷新令牌会轮换会话编号，待核对记录与服务端一样按 Host 操作者归属，写入仍由当前会话授权。
const intents = computed(() => shareIntentStore('host.' + session.currentUser?.id));
const pending = ref(new Map<string, ShareIntent>());
interface BatchReceiptItem { documentId: string; title: string; succeeded: boolean; errorCode: string | null; url: string | null; }
const batchReceipt = ref<{ succeeded: number; total: number; items: BatchReceiptItem[] }>();
const editorForm = reactive({
  documentId: '',
  validDays: '7',
  password: '',
  maxAccessCount: ''
});

const lockedDocument = computed(() => props.presetDocuments?.[0] ?? props.presetDocument ?? null);
const lockedDocuments = computed(() => props.presetDocuments ?? []);
const isBatchPreset = computed(() => lockedDocuments.value.length > 1);
const targets = computed(() => {
  if (lockedDocuments.value.length) return lockedDocuments.value;
  if (lockedDocument.value) return [lockedDocument.value];
  const selected = canBrowse.value && documentOptions.value.find(item => item.id === editorForm.documentId);
  return selected ? [selected] : [];
});
const targetKeys = computed(() => targets.value.map(item => item.id.toLowerCase()));
const eligible = computed(() => targets.value.length > 0 && targets.value.length <= maxShareDocuments
  && targets.value.every(isShareCandidate) && new Set(targetKeys.value).size === targets.value.length);
const needsReview = computed(() => !saving.value && pending.value.size > 0);
const retryIntent = computed(() => {
  const first = pending.value.get(targetKeys.value[0] ?? '');
  return first && targetKeys.value.every(key => pending.value.get(key)?.requestKey === first.requestKey) ? first : undefined;
});

// 跨入口重开时重新读取本标签页的未确认请求，不能把不同批次混为一次重试。
function syncReview() {
  const entries = new Map<string, ShareIntent>();
  if (dialogOpen.value) {
    for (const key of targetKeys.value) {
      const intent = intents.value.read(key);
      if (intent) entries.set(key, intent);
    }
  }
  pending.value = entries;
  const original = retryIntent.value;
  if (original) {
    editorForm.validDays = String(original.validDays);
    editorForm.maxAccessCount = original.maxAccessCount?.toString() ?? '';
  }
}

function clearReview(keys: string[], requestKey: string) {
  for (const key of keys) intents.value.clear(key, requestKey);
  syncReview();
}

function acknowledgeReview() {
  if (!dialogOpen.value || !needsReview.value) return;
  for (const [key, intent] of pending.value) intents.value.clear(key, intent.requestKey);
  syncReview();
}

function resetEditor(): void {
  accepting.value = false; saving.value = false; optionsLoading.value = false; documentOptions.value = [];
  optionsFailed.value = false; nextPage.value = 1;
  pending.value.clear();
  batchReceipt.value = undefined;
  Object.assign(editorForm, { documentId: '', validDays: '7', password: '', maxAccessCount: '' });
}
const scope = useAuthorizedViewScope(session, () => {
  resetEditor();
  if (props.open) emit('update:open', false);
}, () => {
  if (!initialized) { initialized = true; if (props.open) initializeEditor(); }
});
watch(sessionBlocked, blocked => { if (blocked) scope.invalidate(); }, { flush: 'sync' });
const dialogOpen = computed({
  get: () => props.open && accepting.value && canCreate.value,
  set: (value: boolean) => {
    // 父组件尚未回写 open 时也必须立即取消，防止迟到创建结果继续发出。
    if (!value) scope.invalidate();
    else emit('update:open', true);
  }
});
watch([dialogOpen, targetKeys], syncReview, { flush: 'sync' });
watch(() => editorForm.documentId, () => { editorForm.password = ''; }, { flush: 'sync' });
function initializeEditor(): void {
  if (!viewActive.value) return;
  initialized = true;
  resetEditor();
  if (!canCreate.value) return;
  accepting.value = true;
  editorForm.documentId = lockedDocument.value?.id ?? '';
  if (!lockedDocument.value && canBrowse.value) void loadDocumentOptions();
}
// 关闭同步取消；开启等同一轮父属性完整写入后再初始化，避免预设文档触发误关闭。
watch(() => props.open, open => { if (!open) scope.invalidate(); }, { flush: 'sync' });
watch(() => props.open, open => { if (open) initializeEditor(); });
watch(() => JSON.stringify([props.parentReadPermission, props.presetDocument, props.presetDocuments]),
  () => { if (accepting.value) scope.invalidate(); }, { flush: 'sync' });

async function loadDocumentOptions() {
  const page = nextPage.value;
  if (!dialogOpen.value || lockedDocument.value || !page || optionsLoading.value || saving.value) return;
  const request = scope.begin('document.host_documents.read');
  if (!request) return;
  optionsLoading.value = true;
  optionsFailed.value = false;
  try {
    const result = await listDocumentItems(page, 100, { status: 1 }, request.signal);
    if (!request.current() || !dialogOpen.value) return;
    if (result.page !== page || result.pageSize !== 100 || result.items.length > 100
      || (page * 100 < result.total && !result.items.length)) throw new Error('client.invalid_document_item_page');
    const options = new Map(documentOptions.value.map(item => [item.id.toLowerCase(), item]));
    for (const item of result.items) {
      const key = item.id.toLowerCase();
      if (isShareCandidate(item)) options.set(key, item);
      else options.delete(key);
    }
    documentOptions.value = [...options.values()];
    nextPage.value = page * 100 < result.total ? page + 1 : null;
  } catch {
    if (request.current()) optionsFailed.value = true;
  } finally {
    if (request.current()) optionsLoading.value = false;
    request.finish();
  }
}

function documentOptionLabel(item: HostDocumentItemResponse): string {
  return `${item.title} (${item.documentNo})`;
}

async function submitCreate(retry = false) {
  if (saving.value || batchReceipt.value || !props.open || !accepting.value || !canCreate.value) return;
  if (optionsLoading.value) return;
  const previousKey = retryIntent.value?.requestKey;
  syncReview();
  const previous = retry ? retryIntent.value : undefined;
  if (retry ? !previous || previousKey !== previous.requestKey : needsReview.value) return;
  const documentIds = targets.value.map(item => item.id);
  if (!eligible.value) {
    showWarning(t('documentShares.selectDocumentRequired'));
    return;
  }
  if (previous && previous.hasPassword !== !!editorForm.password) {
    showWarning(t('documentShares.retryPassword'));
    return;
  }
  const validDays = Number(editorForm.validDays);
  if (!/^\d+$/u.test(editorForm.validDays.trim()) || !Number.isInteger(validDays) || validDays < 1 || validDays > 365) {
    showWarning(t('documentShares.validDaysInvalid'));
    return;
  }
  const maxAccessCount = editorForm.maxAccessCount.trim()
    ? Number(editorForm.maxAccessCount)
    : null;
  if (maxAccessCount !== null && (!/^\d+$/u.test(editorForm.maxAccessCount.trim()) || !Number.isInteger(maxAccessCount) || maxAccessCount < 1 || maxAccessCount > 2147483647)) {
    showWarning(t('documentShares.maxAccessCountInvalid'));
    return;
  }
  const password = editorForm.password || null;
  if (!validSharePassword(password)) {
    showWarning(t('documentShares.passwordInvalid'));
    return;
  }
  const requestKey = previous?.requestKey ?? crypto.randomUUID();
  const titles = new Map(lockedDocuments.value.map(item => [item.id.toLowerCase(), item.title]));
  const request = scope.begin('document.host_shares.create');
  if (!request) return;
  saving.value = true;
  const keys = targetKeys.value;
  for (const key of keys) intents.value.write(key, { requestKey, validDays, maxAccessCount, hasPassword: !!password });
  syncReview();
  try {
    if (documentIds.length > 1) {
      const batch = await batchCreateDocumentShares({
        documentIds,
        requestKey,
        validDays,
        password,
        maxAccessCount
      }, request.signal);
      if (!request.current() || !props.open || !canCreate.value) return;
      // 保留逐文档结果供用户核对；不自动重交整批，避免成功项重复创建。
      batchReceipt.value = { succeeded: batch.succeededCount, total: documentIds.length, items: batch.results.map(item => ({
        documentId: item.documentId, title: titles.get(item.documentId.toLowerCase()) ?? item.documentId,
        succeeded: item.succeeded, errorCode: item.errorCode,
        url: item.succeeded && item.share ? buildDocumentShareUrl(item.share.shareCode) : null
      })) };
      editorForm.password = '';
      clearReview(keys, requestKey);
      emit('batchCreated', batch.succeededCount, documentIds.length);
      return;
    }
    const share = await createDocumentShare({
      documentId: documentIds[0]!,
      requestKey,
      validDays,
      password,
      maxAccessCount
    }, request.signal);
    if (!request.current() || !props.open || !canCreate.value) return;
    const shareUrl = buildDocumentShareUrl(share.shareCode);
    clearReview(keys, requestKey);
    emit('created', share, shareUrl);
    dialogOpen.value = false;
  } catch (error) {
    if (!request.current()) return;
    if (!previous && isFullNetProblemDetails(error) && error.status >= 400 && error.status < 500 && error.status !== 408) {
      clearReview(keys, requestKey);
      showError(t('documentShares.operationFailed'));
    } else {
      editorForm.password = '';
      if (isFullNetProblemDetails(error) && error.code === 'document.host_share.request_conflict')
        showError(t('documentShares.retryConflict'));
    }
  } finally {
    if (request.current()) saving.value = false;
    request.finish();
  }
}

async function copyReceiptLink(url: string): Promise<void> {
  if (!props.open || !accepting.value || !canCreate.value || !batchReceipt.value?.items.some(item => item.succeeded && item.url === url)) return;
  const request = scope.begin('document.host_shares.create'); if (!request) return;
  try { await navigator.clipboard.writeText(url); if (request.current()) showSuccess(t('documentShares.copyLinkSuccess')); }
  catch { if (request.current()) showError(t('documentShares.operationFailed')); }
  finally { request.finish(); }
}
function viewShares(): void {
  if ((!batchReceipt.value && !needsReview.value) || !props.open || !accepting.value || !canCreate.value || !session.can('document.host_shares.read')) return;
  emit('viewShares'); dialogOpen.value = false;
}
</script>

<template>
  <ArtFormDialog
    v-model:open="dialogOpen"
    :title="t(batchReceipt ? 'documentShares.batchResultsTitle' : 'documentShares.createDialogTitle')"
    :saving="saving"
    :confirm-label="t('users.confirm')"
    :cancel-label="t(batchReceipt ? 'documentShares.closeReceipt' : 'users.cancel')"
    confirm-test-id="document-share-editor-submit"
    :show-confirm="canCreate && !batchReceipt && !needsReview"
    :confirm-disabled="!eligible || optionsLoading"
    @confirm="submitCreate()"
  >
    <section v-if="batchReceipt" data-testid="document-share-batch-receipt">
      <ElAlert :title="t('documentShares.batchCreateResult', { succeeded: batchReceipt.succeeded, total: batchReceipt.total })" :type="batchReceipt.succeeded === batchReceipt.total ? 'success' : 'warning'" :closable="false" />
      <ElTable :data="batchReceipt.items" max-height="320">
        <ElTableColumn prop="title" :label="t('documentShares.documentTitle')" min-width="160" />
        <ElTableColumn :label="t('documentShares.batchItemResult')" min-width="180">
          <template #default="{ row }">
            <span>{{ t(row.succeeded ? 'documentShares.batchItemCreated' : 'documentShares.batchItemFailed') }}</span>
            <code v-if="!row.succeeded && row.errorCode" translate="no"> {{ row.errorCode }}</code>
          </template>
        </ElTableColumn>
        <ElTableColumn :label="t('documentShares.shareLink')" min-width="240">
          <template #default="{ row }"><template v-if="row.url">
            <ElInput :model-value="row.url" readonly />
            <ElButton data-testid="document-share-receipt-copy" @click="copyReceiptLink(row.url)">{{ t('documentShares.copyLink') }}</ElButton>
          </template></template>
        </ElTableColumn>
      </ElTable>
      <ElButton v-if="session.can('document.host_shares.read')" data-testid="document-share-receipt-view" @click="viewShares">{{ t('documentShares.viewShares') }}</ElButton>
    </section>
    <el-form v-else :disabled="saving" data-testid="document-share-editor-form" label-width="120px">
      <el-form-item v-if="isBatchPreset" :label="t('documentShares.documentLabel')">
        <ul class="document-share-create-dialog__batch-list">
          <li v-for="item in lockedDocuments" :key="item.id" translate="no">
            {{ item.title }} · {{ item.documentNo }}
          </li>
        </ul>
      </el-form-item>
      <el-form-item v-else-if="lockedDocument" :label="t('documentShares.documentLabel')">
        <span translate="no">{{ lockedDocument.title }} · {{ lockedDocument.documentNo }}</span>
      </el-form-item>
      <el-form-item v-else required :label="t('documentShares.documentLabel')">
        <ElAlert v-if="!canBrowse" type="warning" :closable="false" :title="t('documentShares.browseRequired')" />
        <el-select
          v-else
          v-model="editorForm.documentId"
          filterable
          clearable
          :loading="optionsLoading"
          :placeholder="t('documentShares.selectDocument')"
          data-testid="document-share-document-select"
          style="width: 100%"
        >
          <el-option
            v-for="item in documentOptions"
            :key="item.id"
            :label="documentOptionLabel(item)"
            :value="item.id"
          />
        </el-select>
        <ElAlert v-if="optionsFailed" type="error" :closable="false" :title="t('documentShares.optionsFailed')" />
        <ElButton v-if="canBrowse && nextPage && !optionsLoading" @click="loadDocumentOptions">
          {{ t(optionsFailed ? 'documentShares.retryOptions' : 'documentShares.moreOptions') }}
        </ElButton>
      </el-form-item>
      <ElAlert v-if="lockedDocument && !eligible" type="warning" :closable="false" :title="t('documentShares.invalidTargets')" />
      <section v-if="needsReview" data-testid="document-share-review">
        <ElAlert type="warning" :closable="false" :title="t('documentShares.reviewRequired')" />
        <ElButton v-if="session.can('document.host_shares.read')" @click="viewShares">{{ t('documentShares.viewShares') }}</ElButton>
        <ElButton v-if="retryIntent" data-testid="document-share-retry" :disabled="optionsLoading || !eligible" @click="submitCreate(true)">
          {{ t('documentShares.retryOriginal') }}
        </ElButton>
        <ElButton data-testid="document-share-acknowledge" @click="acknowledgeReview">{{ t('documentShares.reviewed') }}</ElButton>
      </section>
      <el-form-item required :label="t('documentShares.validDays')">
        <el-input v-model="editorForm.validDays" :disabled="needsReview" autocomplete="off" />
      </el-form-item>
      <el-form-item :label="t('documentShares.passwordOptional')">
        <el-input v-model="editorForm.password" :disabled="needsReview && !retryIntent?.hasPassword" type="password" show-password autocomplete="new-password" />
      </el-form-item>
      <el-form-item :label="t('documentShares.maxAccessCount')">
        <el-input v-model="editorForm.maxAccessCount" :disabled="needsReview" autocomplete="off" />
      </el-form-item>
    </el-form>
  </ArtFormDialog>
</template>

<style scoped>
.document-share-create-dialog__batch-list {
  margin: 0;
  padding-left: 18px;
  max-height: 160px;
  overflow: auto;
}
</style>
