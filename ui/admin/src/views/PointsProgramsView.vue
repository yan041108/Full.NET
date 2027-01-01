<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue';
import { ElButton, ElCard, ElForm, ElFormItem, ElInput, ElInputNumber, ElMessageBox, ElOption, ElSelect } from 'element-plus';
import { isFullNetProblemDetails, isPointsAmount, isPointsId, type PointsProgram, type PointsReview } from '@fullnet/client-contracts';
import GrowthCampaigns from './GrowthCampaigns.vue';
import GrowthContributions from './GrowthContributions.vue';
import GrowthPromoters from './GrowthPromoters.vue';
import GrowthReferralBudgets from './GrowthReferralBudgets.vue';
import GrowthReferralChannels from './GrowthReferralChannels.vue';
import MallInventory from './MallInventory.vue';
import PhysicalMallDesk from './PhysicalMallDesk.vue';
import MallAppeals from './MallAppeals.vue';
import MallRecovery from './MallRecovery.vue';
import GrowthMergeCases from './GrowthMergeCases.vue';
import GrowthRewards from './GrowthRewards.vue';
import { listPrograms, listReviews, postPoints, reconcile } from '../api/points';
import { usePermission } from '../auth/permission';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';

const { can } = usePermission();
const { t } = useAdminI18n();
const plans = ref<PointsProgram[]>([]);
const selected = ref('');
const unsettled = ref('');
watch(selected, () => { unsettled.value = ''; }, { flush: 'sync' });
const previous = computed(() => plans.value.find(item => item.status === 'Paused'));
const plan = computed(() => plans.value.find(item => item.id === selected.value));
const reviews = ref<PointsReview[]>([]);
const busy = ref(false);
const limit = ref('');
const days = ref(365);
const user = ref('');
const amount = ref('');
const original = ref('');
const reason = ref('');
const canEdit = computed(() => can('points.grants.create') || can('points.adjustments.create') || can('points.accounts.reconcile'));
// 提交结果未知时保持同一业务键，直到收到成功回执或用户修改业务输入。
const keys = new Map<string, string>();
let revision = 0;
let sessionVersion = 0;
const session = useSessionStore();

// 切换身份时清空审批明细及尚未确认的操作，拒绝上一会话的迟到响应。
watch(() => [session.currentUser?.id, session.currentUser?.tenantId, session.currentUser?.sessionId,
  can('points.programs.read')], () => {
  sessionVersion++;
  revision++;
  keys.clear();
  selected.value = '';
  reviews.value = [];
  plans.value = [];
  limit.value = user.value = amount.value = reason.value = original.value = '';
  void refresh();
}, { flush: 'sync' });

async function loadReviews() {
  const current = ++revision;
  reviews.value = [];
  if (!selected.value || !can('points.requests.read')) return;
  try {
    const result = await listReviews(selected.value);
    if (current === revision && can('points.requests.read')) reviews.value = result;
  } catch (error) { showProblem(error, t('points.failed')); }
}
watch([selected, () => can('points.requests.read')], loadReviews);

async function refresh() {
  if (!can('points.programs.read')) return;
  try {
    const started = sessionVersion;
    const result = await listPrograms();
    if (started !== sessionVersion || !can('points.programs.read')) return;
    plans.value = result;
    if (!plan.value) selected.value = plans.value[0]?.id ?? '';
    else await loadReviews();
  } catch (error) { showProblem(error, t('points.failed')); }
}
onMounted(refresh);

async function submit(path: string, payload: object, keyed = false) {
  if (busy.value) return;
  busy.value = true;
  const started = sessionVersion;
  const target = selected.value;
  const originalPlan = path.endsWith('/switches') ? previous.value?.id : target;
  unsettled.value = '';
  try {
    try { await ElMessageBox.confirm(t('points.confirm'), t('navigation.points.title')); }
    catch { return; }
    if (started !== sessionVersion) return;
    const fingerprint = JSON.stringify([path, payload]);
    if (keyed && !keys.has(fingerprint)) keys.set(fingerprint, crypto.randomUUID());
    await postPoints(path, keyed ? { ...payload, requestId: keys.get(fingerprint) } : payload);
    if (started !== sessionVersion) return;
    keys.delete(fingerprint);
    showSuccess(t('points.done'));
    if (keyed) { reason.value = ''; original.value = ''; amount.value = ''; }
    await refresh();
  } catch (error) {
    if (started !== sessionVersion || target !== selected.value) return;
    if (originalPlan && isFullNetProblemDetails(error) && error.status === 409 && error.code === 'points.growth.unsettled') {
      unsettled.value = originalPlan;
    } else showProblem(error, t('points.failed'));
  } finally { busy.value = false; }
}

function openPlan() {
  if (!isPointsAmount(limit.value) || limit.value === '0' || !days.value) return showWarning(t('points.invalid'));
  void submit('', { budgetLimit: limit.value, validDays: days.value }, true);
}

function switchPlan() {
  if (!plan.value || !previous.value) return;
  void submit('/' + plan.value.id + '/switches', {
    previousId: previous.value.id, previousVersion: previous.value.version, version: plan.value.version
  });
}

function change(action: string) {
  if (plan.value) void submit('/' + plan.value.id + '/' + action, { version: plan.value.version });
}

function apply(adjustment: boolean) {
  if (!plan.value || !isPointsId(user.value) || !reason.value.trim()
    || (adjustment && original.value && !isPointsId(original.value))
    || (!adjustment && (!isPointsAmount(amount.value) || amount.value === '0'))) return showWarning(t('points.invalid'));
  void submit('/' + plan.value.id + (adjustment ? '/adjustments' : '/grants'), {
    userId: user.value, reason: reason.value.trim(),
    ...(adjustment ? { originalId: original.value || null } : { amount: amount.value })
  }, true);
}

function review(item: PointsReview, approve: boolean) {
  const kind = ['Grant', 'Checkin', 'Login', 'Workflow', 'Learning', 'Activation'].includes(item.operationKind) ? 'grants' : 'adjustments';
  void submit('/' + selected.value + '/' + kind + '/' + item.id + '/reviews', {
    requestId: item.requestId, userId: item.userId, amount: item.amount, originalId: item.originalId, approve
  });
}

async function check() {
  if (!plan.value || !isPointsId(user.value)) return showWarning(t('points.invalid'));
  busy.value = true;
  try {
    if (await reconcile(plan.value.id, user.value)) showSuccess(t('points.balanced'));
    else showWarning(t('points.blocked'));
    await refresh();
  } catch (error) { showProblem(error, t('points.failed')); }
  finally { busy.value = false; }
}
</script>

<template>
  <section v-if="can('points.programs.read')" class="art-page-stack">
    <ElCard>
      <template #header>
        <div class="points-row"><strong>{{ t('navigation.points.title') }}</strong>
          <ElButton :disabled="busy" @click="refresh">{{ t('points.refresh') }}</ElButton>
        </div>
      </template>
      <ElForm v-if="can('points.programs.create')" inline :disabled="busy" @submit.prevent="openPlan">
        <ElFormItem required :label="t('points.budget')"><ElInput v-model="limit" maxlength="19" /></ElFormItem>
        <ElFormItem required :label="t('points.days')"><ElInputNumber v-model="days" :precision="0" :min="1" :max="3650" /></ElFormItem>
        <ElButton type="primary" native-type="submit">{{ t('points.create') }}</ElButton>
      </ElForm>
      <ElSelect v-if="plans.length" v-model="selected" :disabled="busy" :aria-label="t('navigation.points.title')">
        <ElOption v-for="item in plans" :key="item.id" :value="item.id"
          :label="item.productCode + ' · ' + t(`points.${item.status}`) + ' · ' + item.id" />
      </ElSelect>
      <p v-else>{{ t('points.empty') }}</p>
      <template v-if="plan">
        <p>{{ t('points.author') }} · {{ plan.createdById }}</p>
        <div class="points-row">
          <span>{{ t('points.budget') }} <b>{{ plan.budgetLimit }}</b></span>
          <span>{{ t('points.reserved') }} <b>{{ plan.reserved }}</b></span>
          <span>{{ t('points.issued') }} <b>{{ plan.issued }}</b></span>
          <span>{{ t('points.days') }} <b>{{ plan.validDays }}</b></span>
        </div>
        <div class="points-row">
          <template v-if="previous && plan.status === 'Draft'">
            <ElButton v-if="can('points.budgets.approve') && can('points.programs.clear')" :disabled="busy" @click="switchPlan">
              {{ t('points.switch') }} · {{ previous.id }}
            </ElButton>
          </template>
          <ElButton v-else-if="can('points.budgets.approve') && ['Draft', 'Paused'].includes(plan.status)" :disabled="busy" @click="change('activations')">{{ t('points.activate') }}</ElButton>
          <ElButton v-if="can('points.programs.pause') && plan.status === 'Active'" :disabled="busy" @click="change('pauses')">{{ t('points.pause') }}</ElButton>
          <ElButton v-if="can('points.programs.clear') && plan.status === 'Paused'" :disabled="busy" @click="change('clearings')">{{ t('points.clear') }}</ElButton>
          <ElButton v-if="can('points.programs.archive') && plan.status === 'Clearing'" :disabled="busy" @click="change('archives')">{{ t('points.archive') }}</ElButton>
        </div>
      </template>
    </ElCard>
    <ElCard v-if="plan && canEdit">
      <ElForm label-position="top" :disabled="busy" @submit.prevent>
        <ElFormItem required :label="t('points.user')"><ElInput v-model.trim="user" /></ElFormItem>
        <ElFormItem v-if="can('points.grants.create')" required :label="t('points.amount')"><ElInput v-model.trim="amount" maxlength="19" /></ElFormItem>
        <ElFormItem v-if="can('points.adjustments.create')" :label="t('points.original')"><ElInput v-model.trim="original" /></ElFormItem>
        <ElFormItem v-if="can('points.grants.create') || can('points.adjustments.create')" required :label="t('points.reason')"><ElInput v-model="reason" maxlength="160" /></ElFormItem>
        <ElButton v-if="can('points.grants.create') && plan.status === 'Active'" type="primary" @click="apply(false)">{{ t('points.grant') }}</ElButton>
        <ElButton v-if="can('points.adjustments.create')" @click="apply(true)">{{ t('points.adjust') }}</ElButton>
        <ElButton v-if="can('points.accounts.reconcile')" @click="check">{{ t('points.check') }}</ElButton>
      </ElForm>
    </ElCard>
    <aside v-if="unsettled" class="settlement-alert" role="alert">
      <strong>{{ t('points.unsettled') }}</strong>
      <p>{{ t('points.drain') }} · {{ unsettled }}</p>
      <ElButton v-if="selected !== unsettled && can('growth.rewards.read')" @click="selected = unsettled">
        {{ t('points.inspectPrevious') }}
      </ElButton>
    </aside>
    <MallInventory v-if="can('mall.inventory.read')" />
    <PhysicalMallDesk v-if="can('mall.warehouses.manage') || can('mall.physical_skus.publish') || can('mall.physical_skus.revise')
      || can('mall.shipments.create') || can('mall.physical_after_sales.approve') || can('mall.physical_inventory.reconcile')" />
    <MallAppeals v-if="can('mall.appeals.read')" />
    <MallRecovery v-if="can('mall.orders.inspect')" />
    <GrowthPromoters v-if="can('growth.promoters.read')" />
    <GrowthContributions v-if="can('growth.contributions.read') || can('growth.contributions.create')" />
    <GrowthReferralBudgets v-if="can('growth.referral_budgets.read')" />
    <GrowthReferralChannels v-if="can('growth.referral_channels.read')" />
    <GrowthMergeCases v-if="can('growth.merge_cases.read')" />
    <GrowthRewards v-if="plan && can('growth.rewards.read') && plan.status !== 'Draft'"
      :key="'rewards-' + plan.id + plan.status" :program-id="plan.id" :historical="['Clearing', 'Archived'].includes(plan.status)" />
    <GrowthCampaigns v-if="plan && can('growth.campaigns.read') && ['Active', 'Paused'].includes(plan.status)"
      :key="plan.id" :program-id="plan.id" :active="plan.status === 'Active'" />
    <ElCard v-if="can('points.requests.read') && reviews.length" :header="t('points.pending')">
      <article v-for="item in reviews" :key="item.id">
        <b>{{ t(`points.${item.operationKind}`) }} · {{ item.amount }}</b> {{ item.reason }}
        <p>ID · {{ item.id }}</p>
        <p>{{ t('points.user') }} · {{ item.userId }}</p>
        <p>{{ t('points.author') }} · {{ item.createdById }}</p>
        <p v-if="item.originalId">{{ item.originalId }}</p>
        <template v-if="can(['Grant', 'Checkin', 'Login', 'Workflow', 'Learning', 'Activation'].includes(item.operationKind) ? 'points.grants.approve' : 'points.adjustments.approve')">
          <ElButton type="primary" :disabled="busy" @click="review(item, true)">{{ t('points.approve') }}</ElButton>
          <ElButton :disabled="busy" @click="review(item, false)">{{ t('points.reject') }}</ElButton>
        </template>
      </article>
    </ElCard>
  </section>
</template>

<style scoped>
.settlement-alert { padding: 16px; border-left: 4px solid var(--el-color-warning); background: var(--el-color-warning-light-9); overflow-wrap: anywhere; }
.points-row { display: flex; flex-wrap: wrap; align-items: center; gap: 16px; margin-block: 12px; }
article { padding-block: 14px; border-bottom: 1px solid var(--el-border-color); overflow-wrap: anywhere; }
</style>
