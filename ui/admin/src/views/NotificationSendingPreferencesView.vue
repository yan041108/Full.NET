<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { ElAlert, ElButton, ElCard } from 'element-plus';
import 'element-plus/theme-chalk/el-alert.css';
import 'element-plus/theme-chalk/el-switch.css';
import { isGuid, type NotificationPreferenceResponse } from '@fullnet/client-contracts';
import { useAuthorizedViewScope } from '../composables/useAuthorizedViewScope';
import NotificationPreferenceEditor from '../components/NotificationPreferenceEditor.vue';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { showProblem, showSuccess } from '../feedback/fullNetMessage';
import {
  listMyNotificationPreferences,
  listMyNotificationPreferenceChannels,
  updateMyNotificationPreference
} from '../api/notification-platform';

defineOptions({ name: 'NotificationSendingPreferencesView' });
const session = useSessionStore();
const { t } = useAdminI18n();
const preferences = ref<NotificationPreferenceResponse[]>([]);
const channels = ref<string[]>([]);
const loading = ref(false);
const savingChannel = ref<string>();
const loadFailed = ref(false);
const canRead = computed(() => {
  const user = session.currentUser;
  if (session.switching || !user || !session.can('notifications.preferences.read')) return false;
  return user.tenantId === null ? user.scope === 'host'
    : isGuid(user.tenantId) && user.scope === 'tenant:' + user.tenantId.replaceAll('-', '').toLowerCase();
});
const canUpdate = computed(() => session.can('notifications.preferences.update'));

const scope = useAuthorizedViewScope(session, reset, load);

function reset(): void {
  preferences.value = [];
  channels.value = [];
  savingChannel.value = undefined;
  loading.value = loadFailed.value = false;
}

watch(() => session.switching, switching => {
  scope.invalidate();
  if (!switching) void load();
}, { flush: 'sync' });

function isOwnPreference(item: NotificationPreferenceResponse): boolean {
  return item.userId === session.currentUser?.id && Number.isSafeInteger(item.version) && item.version > 0;
}

/** 渠道以服务端描述器为准，未登记偏好按默认未同意营销显示，不伪造持久化记录。 */
async function load(): Promise<void> {
  if (!canRead.value || loading.value || savingChannel.value) return;
  const request = scope.begin('notifications.preferences.read');
  if (!request) return;
  // 刷新时卸载旧编辑器，避免相同渠道、相同初值的未保存草稿被复用。
  reset();
  loading.value = true;
  try {
    const [items, declaredChannels] = await Promise.all([
      listMyNotificationPreferences(request.signal),
      listMyNotificationPreferenceChannels(request.signal)
    ]);
    if (!request.current()) return;
    if (declaredChannels.some(key => !key || key !== key.trim())
      || new Set(declaredChannels).size !== declaredChannels.length
      || items.some(item => !isOwnPreference(item))
      || new Set(items.map(item => item.channelKey)).size !== items.length) {
      throw new Error('client.preference_directory_mismatch');
    }
    preferences.value = items;
    channels.value = declaredChannels;
  } catch {
    if (request.current()) loadFailed.value = true;
  } finally {
    if (request.current()) {
      loading.value = false;
      // 并发读取任一失败时，取消另一条仍在途的请求。
      if (loadFailed.value) request.cancel();
    }
    request.finish();
  }
}

function preference(channel: string): NotificationPreferenceResponse | undefined {
  return preferences.value.find(item => item.channelKey === channel);
}

async function save(channel: string, value: {
  optedOut: boolean; marketingConsent: boolean; quietHoursJson: string | null;
}): Promise<void> {
  if (!canRead.value || !canUpdate.value || savingChannel.value || loading.value) return;
  if (!channels.value.includes(channel)) return;
  const request = scope.begin('notifications.preferences.update');
  if (!request) return;
  const previous = preference(channel);
  savingChannel.value = channel;
  try {
    const updated = await updateMyNotificationPreference(channel, {
      channelKey: channel,
      channelOptedOut: value.optedOut,
      marketingConsentGranted: value.marketingConsent,
      quietHoursJson: value.quietHoursJson
    }, request.signal);
    if (!request.current()) return;
    if (!isOwnPreference(updated) || updated.channelKey !== channel
      || (previous && (updated.id !== previous.id || updated.version <= previous.version))) {
      throw new Error('client.preference_receipt_mismatch');
    }
    preferences.value = [...preferences.value.filter(item => item.channelKey !== channel), updated];
    showSuccess(t('notificationSendingPreferences.saved'));
  } catch (error) {
    if (request.current()) showProblem(error, t('notificationSendingPreferences.saveFailed'));
  } finally {
    if (request.current()) savingChannel.value = undefined;
    request.finish();
  }
}
</script>

<template>
  <section class="art-page-stack art-full-height">
    <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('notificationSendingPreferences.title') }}</h1>
    <ElAlert type="info" :title="t('notificationSendingPreferences.hint')" :closable="false" />
    <ElButton v-if="canRead" :loading="loading" :disabled="Boolean(savingChannel)"
      data-testid="preferences-refresh" @click="load">{{ t('notificationPreferences.refresh') }}</ElButton>
    <ElAlert v-if="loadFailed" type="error" :title="t('notificationSendingPreferences.loadFailed')" :closable="false" />
    <div class="preferences-grid">
      <ElCard v-for="channel in channels" :key="channel" shadow="never" :data-channel="channel">
        <NotificationPreferenceEditor :key="preference(channel)?.version ?? 0" :channel-key="channel"
          :opted-out="preference(channel)?.channelOptedOut ?? false"
          :marketing-consent="preference(channel)?.marketingConsentGranted ?? false"
          :quiet-hours-json="preference(channel)?.quietHoursJson ?? null"
          :can-update="canUpdate && canRead" :saving="Boolean(savingChannel)"
          @save="save(channel, $event)" />
      </ElCard>
    </div>
  </section>
</template>

<style scoped>
.preferences-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 280px), 1fr));
  gap: 12px;
  overflow: auto;
  min-height: 0;
}
</style>
