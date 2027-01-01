<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue';
import { ElButton, ElCard, ElOption, ElSelect, ElTable, ElTableColumn } from 'element-plus';
import type { ReferralChannelSummary, ReferralPeriod } from '@fullnet/client-contracts';
import { getReferralChannels } from '../api/growth-referral-channels';
import { usePermission } from '../auth/permission';
import { useSessionStore } from '../auth/session';
import { showProblem } from '../feedback/fullNetMessage';
import { useAdminI18n } from '../i18n/adminI18n';

const { t } = useAdminI18n();
const { can } = usePermission();
const session = useSessionStore();
const permission = 'growth.referral_channels.read';
const days = ref<ReferralPeriod>(30);
const summary = ref<ReferralChannelSummary>();
const busy = ref(false);
let revision = 0;

async function load() {
  if (busy.value || !can(permission)) return;
  const current = revision;
  busy.value = true;
  summary.value = undefined;
  try {
    const result = await getReferralChannels(days.value);
    if (current === revision) summary.value = result;
  } catch (error) {
    if (current === revision) showProblem(error, t('referralChannels.failed'));
  } finally {
    if (current === revision) busy.value = false;
  }
}

// 切换账户或权限时作废尚未完成的统计查询。
watch(() => [session.currentUser?.id, session.currentUser?.tenantId, session.currentUser?.sessionId, can(permission)], () => {
  revision++;
  summary.value = undefined;
  busy.value = false;
}, { flush: 'sync' });
watch(days, () => { summary.value = undefined; });
onBeforeUnmount(() => { revision++; });
</script>

<template>
  <ElCard class="referral-channel-report">
    <template #header><strong>{{ t('referralChannels.title') }}</strong></template>
    <form class="report-filters" @submit.prevent="load">
      <ElSelect v-model="days" :disabled="busy" :aria-label="t('referralChannels.period')">
        <ElOption :value="7" :label="t('referralChannels.last7')" />
        <ElOption :value="30" :label="t('referralChannels.last30')" />
      </ElSelect>
      <ElButton native-type="submit" :loading="busy">{{ t('referralChannels.lookup') }}</ElButton>
    </form>
    <p v-if="summary" class="report-window">{{ summary.fromUtc }} – {{ summary.untilUtc }} (UTC)</p>
    <ElTable v-if="summary" :data="summary.items" row-key="channelNo" stripe max-height="460">
      <ElTableColumn prop="channelNo" :label="t('referralChannels.channel')" min-width="84" />
      <ElTableColumn prop="captured" :label="t('referralChannels.captured')" min-width="110" />
      <ElTableColumn prop="attributed" :label="t('referralChannels.attributed')" min-width="110" />
      <ElTableColumn prop="requested" :label="t('referralChannels.requested')" min-width="110" />
    </ElTable>
  </ElCard>
</template>

<style scoped>
.report-filters { display: flex; flex-wrap: wrap; gap: 8px; }
.report-filters .el-select { width: min(100%, 180px); }
.report-window { overflow-wrap: anywhere; }
</style>
