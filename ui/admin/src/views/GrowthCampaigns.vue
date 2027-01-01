<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import { ElButton, ElCard, ElCheckbox, ElForm, ElFormItem, ElInputNumber, ElMessageBox, ElOption, ElSelect, ElTag } from 'element-plus';
import { isPointsAmount, stackingModes, supportsStacking, type StackingMode, type CampaignBudget, type CampaignItem, type CampaignPage } from '@fullnet/client-contracts';
import { changeCampaign, createCampaign, getCampaignBudget, listCampaigns, type CampaignAction } from '../api/growth-campaigns';
import { usePermission } from '../auth/permission';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';

const props = defineProps<{ programId: string; active: boolean }>();
const { can } = usePermission();
const session = useSessionStore();
const { t } = useAdminI18n();
const page = ref<CampaignPage>();
const sourceVersion = ref<number>();
const source = computed(() => page.value?.sources.find(x => x.version === sourceVersion.value));
const start = ref('');
const end = ref('');
const login = ref(0);
const workflow = ref(0);
const learning = ref(false);
const region = ref<string>();
const mode = ref<StackingMode>('Independent');
const choices = computed(() => stackingModes.filter(option => supportsStacking(option, login.value > 0, workflow.value > 0, learning.value)));
watch(choices, options => {
  if (!options.includes(mode.value)) mode.value = 'Independent';
});
const limit = ref('');
const usage = ref<CampaignBudget>();
const busy = ref(false);
const failed = ref(false);
const keys = new Map<string, string>();
let epoch = 0;

function utc(value: string) {
  return new Date(value).toISOString().slice(0, 19).replace('T', ' ');
}

function timestamp(value: string) {
  return value.length === 16 ? value + ':00Z' : value + 'Z';
}

watch(source, value => {
  region.value = undefined;
  mode.value = 'Independent';
  if (!value) return;
  login.value = value.loginClient ? 2 : 0;
  learning.value = false;
  limit.value = '';
  workflow.value = value.workflowVersionId ? 2 : 0;
  start.value = new Date(Math.max(Date.parse(value.fromUtc), Date.now())).toISOString().slice(0, 19);
  end.value = new Date(value.untilUtc).toISOString().slice(0, 19);
});

async function load(before?: number) {
  if (busy.value || !can('growth.campaigns.read')) return;
  const stamp = epoch;
  busy.value = true;
  failed.value = false;
  usage.value = undefined;
  try {
    const result = await listCampaigns(before);
    if (stamp !== epoch) return;
    if (result.programId !== props.programId) throw new Error('growth.campaign.changed');
    page.value = result;
    if (!source.value) sourceVersion.value = result.sources[0]?.version;
  } catch (error) {
    if (stamp === epoch) {
      page.value = undefined;
      failed.value = true;
      showProblem(error, t('points.failed'));
    }
  } finally { if (stamp === epoch) busy.value = false; }
}

watch(() => [props.programId, session.currentUser?.tenantId, session.currentUser?.id,
  session.currentUser?.sessionId, can('growth.campaigns.read')], () => {
  epoch++;
  page.value = undefined;
  sourceVersion.value = undefined;
  keys.clear();
  usage.value = undefined;
  limit.value = '';
  busy.value = false;
  void load();
}, { immediate: true, flush: 'sync' });
onBeforeUnmount(() => { epoch++; });

function allowed(row: CampaignItem, action: CampaignAction) {
  const owner = session.currentUser?.id === row.createdById;
  const current = props.active && row.programId === props.programId;
  if (row.budgetLimit === '0' && (action === 'simulate' || action === 'publish')) return false;
  if (action === 'simulate') return current && owner && row.status === 'Draft' && can('growth.campaigns.simulate');
  if (action === 'publish' || action === 'reject')
    return !owner && (current || action === 'reject') && row.status === 'Simulated' && can('growth.campaigns.review');
  if (action === 'stop') return ['Active', 'Scheduled'].includes(row.status) && can('growth.campaigns.stop');
  return ['Stopped', 'Ended'].includes(row.status) && can('growth.campaigns.archive');
}

async function submit(operation: () => Promise<CampaignItem>, confirmation?: string) {
  if (busy.value || !can('growth.campaigns.read')) return;
  const stamp = epoch;
  busy.value = true;
  try {
    if (confirmation) {
      try { await ElMessageBox.confirm(confirmation, t('campaign.title')); }
      catch { return; }
    }
    if (stamp !== epoch) return;
    await operation();
    if (stamp !== epoch) return;
    showSuccess(t('points.done'));
    busy.value = false;
    await load();
  } catch (error) {
    if (stamp === epoch) showProblem(error, t('points.failed'));
  } finally { if (stamp === epoch) busy.value = false; }
}

function exceedsBudget(item: CampaignItem) {
  return item.budgetLimit !== '0' && item.simulatedAtUtc && BigInt(item.estimatedPoints) > BigInt(item.budgetLimit);
}

async function inspectBudget(row: CampaignItem) {
  if (busy.value || !can('growth.campaigns.read') || row.programId !== props.programId) return;
  const stamp = epoch;
  usage.value = undefined;
  busy.value = true;
  try {
    const result = await getCampaignBudget(row);
    if (stamp === epoch) usage.value = result;
  } catch (error) {
    if (stamp === epoch) showProblem(error, t('points.failed'));
  } finally { if (stamp === epoch) busy.value = false; }
}

function create() {
  const binding = source.value;
  if (!props.active || !binding || !can('growth.campaigns.create')) return;
  if (!isPointsAmount(limit.value) || limit.value === '0') return showWarning(t('campaign.invalidBudget'));
  if (binding.allowedRegions.length && (!region.value || !binding.allowedRegions.includes(region.value)))
    return showWarning(t('campaign.selectRegion'));
  const draft = { regionCode: region.value ?? null, stackingMode: mode.value, budgetLimit: limit.value, programId: props.programId, sourceVersion: binding.version, startsAtUtc: timestamp(start.value),
    endsAtUtc: timestamp(end.value), loginAmount: String(login.value), workflowAmount: String(workflow.value),
    learningCourseId: learning.value ? binding.learningCourseId : null };
  const from = Date.parse(draft.startsAtUtc);
  const until = Date.parse(draft.endsAtUtc);
  if (!(from < until && from >= Date.parse(binding.fromUtc) && until <= Date.parse(binding.untilUtc))
      || !(login.value || workflow.value || draft.learningCourseId)) return showWarning(t('campaign.invalid'));
  // 响应丢失后同一组输入保持原业务键，不重复创建版本。
  const fingerprint = JSON.stringify(draft);
  const requestId = keys.get(fingerprint) ?? crypto.randomUUID();
  keys.set(fingerprint, requestId);
  void submit(async () => {
    const result = await createCampaign({ ...draft, requestId });
    keys.delete(fingerprint);
    return result;
  });
}

function apply(row: CampaignItem, action: CampaignAction) {
  if (!allowed(row, action)) return;
  const message = action === 'stop' ? t('campaign.stopHint') : t('points.confirm');
  void submit(() => changeCampaign(row, action), action === 'simulate' ? undefined : message);
}
</script>

<template>
  <ElCard v-if="can('growth.campaigns.read')" class="campaigns">
    <template #header>
      <div class="bar">
        <strong>{{ t('campaign.title') }}</strong>
        <ElButton :loading="busy" @click="load()">{{ t('points.refresh') }}</ElButton>
      </div>
    </template>
    <p v-if="failed">{{ t('points.failed') }}</p>
    <template v-if="page">
      <p v-if="!page.sources.length">{{ t('campaign.noSources') }}</p>
      <ElForm v-else-if="active && can('growth.campaigns.create')" label-position="top" :disabled="busy" @submit.prevent="create">
        <p>{{ t('campaign.hint') }}</p>
        <div class="grid">
          <ElFormItem :label="t('campaign.source')">
            <ElSelect v-model="sourceVersion">
              <ElOption v-for="option in page.sources" :key="option.version" :value="option.version"
                :label="'#' + option.version + ' · ' + option.timeZoneId" />
            </ElSelect>
          </ElFormItem>
          <ElFormItem v-if="source?.allowedRegions.length" :label="t('campaign.region')">
            <ElSelect v-model="region" data-testid="campaign-region" :placeholder="t('campaign.selectRegion')">
              <ElOption v-for="code in source.allowedRegions" :key="code" :value="code" :label="code" />
            </ElSelect>
          </ElFormItem>
          <ElFormItem :label="t('campaign.start')"><input v-model="start" :disabled="busy" type="datetime-local" step="1" required /></ElFormItem>
          <ElFormItem :label="t('campaign.end')"><input v-model="end" :disabled="busy" type="datetime-local" step="1" required /></ElFormItem>
          <ElFormItem :label="t('campaign.limit')">
            <input v-model="limit" data-testid="campaign-limit" inputmode="numeric" maxlength="19"
              :disabled="busy" :aria-label="t('campaign.limit')" required />
          </ElFormItem>
          <ElFormItem :label="t('points.Login')">
            <ElInputNumber v-model="login" :disabled="!source?.loginClient" :min="0" :max="4" :precision="0" />
          </ElFormItem>
          <ElFormItem :label="t('points.Workflow')">
            <ElInputNumber v-model="workflow" :disabled="!source?.workflowVersionId" :min="0" :max="4" :precision="0" />
          </ElFormItem>
          <ElFormItem v-if="source?.learningCourseId" :label="t('points.Learning')">
            <ElCheckbox class="course" v-model="learning" :disabled="busy">+3 · {{ source.learningCourseId }}</ElCheckbox>
          </ElFormItem>
          <ElFormItem :label="t('campaign.stacking')">
            <ElSelect v-model="mode" data-testid="campaign-mode" :disabled="choices.length === 1">
              <ElOption v-for="choice in choices" :key="choice" :value="choice" :label="t(`campaign.${choice}` as const)" />
            </ElSelect>
          </ElFormItem>
        </div>
        <small v-if="mode !== 'Independent'">{{ t('campaign.groupHint') }}</small>
        <div v-if="source" class="bar">
          <small>{{ source.loginClient }} {{ source.businessType }} · {{ utc(source.fromUtc) }} — {{ utc(source.untilUtc) }} UTC</small>
          <ElButton native-type="submit" type="primary">{{ t('campaign.create') }}</ElButton>
        </div>
      </ElForm>
      <article v-for="item in page.items" :key="item.id">
        <div class="bar">
          <strong>#{{ item.versionNo }} · {{ item.timeZoneId }}</strong>
          <ElTag>{{ t(`campaign.${item.status}` as const) }}</ElTag>
        </div>
        <p>{{ item.regionCode ?? t('campaign.anyRegion') }} · {{ t(`campaign.${item.stackingMode}` as const) }}</p>
        <p>{{ utc(item.startsAtUtc) }} — {{ utc(item.endsAtUtc) }} UTC</p>
        <small>{{ t('campaign.source') }} #{{ item.sourceVersion }} · {{ item.loginClient }} {{ item.businessType }} {{ item.workflowVersionId }}</small>
        <p>{{ t('points.Login') }} {{ item.loginAmount }} · {{ t('points.Workflow') }} {{ item.workflowAmount }}</p>
        <p v-if="item.learningCourseId">{{ t('points.Learning') }} +3 · {{ item.learningCourseId }}</p>
        <p v-if="item.simulatedAtUtc" class="trial">{{ t('campaign.sample') }} · {{ item.sampleLogins }} × {{ item.loginAmount }}
          + {{ item.sampleWorkflows }} × {{ item.workflowAmount }}<span v-if="item.learningCourseId"> + {{ item.sampleLearning }} × 3</span> = <strong>{{ item.estimatedPoints }}</strong></p>
        <small v-if="item.simulatedAtUtc && (item.regionCode || item.stackingMode !== 'Independent')">{{ t('campaign.trialHint') }}</small>
        <div v-if="item.budgetLimit !== '0'" class="bar">
          <strong>{{ t('campaign.limit') }} · {{ item.budgetLimit }}</strong>
          <ElButton v-if="item.programId === programId && ['Active', 'Ended', 'Stopped', 'Archived', 'Scheduled'].includes(item.status)"
            :disabled="busy" @click="inspectBudget(item)">{{ t('campaign.usage') }}</ElButton>
        </div>
        <p v-else>{{ t('campaign.noBudget') }}</p>
        <p v-if="exceedsBudget(item)" class="over">
          {{ t('campaign.over') }}
        </p>
        <p v-if="usage?.campaignId === item.id" class="usage" role="status">
          {{ t('points.reserved') }} {{ usage.reserved }} · {{ t('points.issued') }} {{ usage.issued }}
          · {{ t('campaign.remaining') }} {{ usage.remaining }}
        </p>
        <small>{{ t('campaign.author') }} {{ item.createdById }}</small>
        <small v-if="item.reviewedById && item.reviewedAtUtc">{{ t('campaign.reviewer') }} {{ item.reviewedById }} · {{ utc(item.reviewedAtUtc) }} UTC</small>
        <small v-if="item.stoppedAtUtc">{{ t('campaign.Stopped') }} · {{ utc(item.stoppedAtUtc) }} UTC</small>
        <div class="actions">
          <ElButton v-if="allowed(item, 'simulate')" :disabled="busy" @click="apply(item, 'simulate')">{{ t('campaign.simulate') }}</ElButton>
          <ElButton v-if="allowed(item, 'publish')" type="primary" :disabled="busy" @click="apply(item, 'publish')">{{ t('campaign.publish') }}</ElButton>
          <ElButton v-if="allowed(item, 'reject')" :disabled="busy" @click="apply(item, 'reject')">{{ t('points.reject') }}</ElButton>
          <ElButton v-if="allowed(item, 'stop')" type="danger" plain :disabled="busy" @click="apply(item, 'stop')">{{ t('campaign.stop') }}</ElButton>
          <ElButton v-if="allowed(item, 'archive')" :disabled="busy" @click="apply(item, 'archive')">{{ t('points.archive') }}</ElButton>
        </div>
      </article>
      <ElButton v-if="page.nextBefore" :disabled="busy" @click="load(page.nextBefore)">{{ t('campaign.older') }}</ElButton>
    </template>
  </ElCard>
</template>

<style scoped>
.bar, .actions { display: flex; gap: 12px; align-items: center; flex-wrap: wrap; }
.course { height: auto; white-space: normal; max-width: 100%; }
.course :deep(.el-checkbox__label), article { overflow-wrap: anywhere; }
.bar { justify-content: space-between; }
.grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(215px, 1fr)); gap: 0 16px; }
input { width: 100%; min-height: 32px; border: 1px solid var(--el-border-color); padding: 0 8px; border-radius: 4px; color: inherit; background: transparent; }
article { border-top: 1px solid var(--el-border-color-lighter); margin-top: 18px; padding: 18px 0 4px; }
small { display: block; overflow-wrap: anywhere; color: var(--el-text-color-secondary); margin: 5px 0; }
.over { color: var(--el-color-danger); }
.usage { font-variant-numeric: tabular-nums; }
.trial { color: var(--el-color-primary); font-variant-numeric: tabular-nums; }
.actions:not(:empty) { margin-top: 14px; }
</style>
