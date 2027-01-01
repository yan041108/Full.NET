<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { ElButton } from 'element-plus';
import { listNotificationProducerScenes } from '../api/notification-platform';
import { useSessionStore } from '../auth/session';
import { useAuthorizedViewScope } from '../composables/useAuthorizedViewScope';
import { useAdminI18n } from '../i18n/adminI18n';
import { listenerAction, listenerChannels, type WorkflowActivityListener } from './workflow-activity-listeners';

const props = defineProps<{ listener?: WorkflowActivityListener; timeout?: 'reminder' | 'escalation'; disabled: boolean }>();
const { t } = useAdminI18n();
const session = useSessionStore();
const permission = 'notifications.producer_scenes.read';
const canCheck = computed(() => session.can(permission) && !session.switching);
const scene = computed(() => props.timeout ? 'workflow.todo.' + props.timeout : 'workflow.activity.' + props.listener?.eventKey);
const channel = computed(() => listenerChannels.find(item => listenerAction(item) === props.listener?.actionKey));
const external = ref<Array<typeof listenerChannels[number]>>([]);
const result = ref<'allowed' | 'blocked' | 'missing' | 'inactive' | 'failed' | 'external' | 'inbox' | 'noInbox'>();
const loading = ref(false);
const scope = useAuthorizedViewScope(session, () => {
  loading.value = false;
  result.value = undefined;
  external.value = [];
}, () => {});

// 行可能按位置复用。切换动作或账号后不展示上一个场景的校验结果。
watch([scene, channel, () => props.listener?.listenerKey, () => session.switching, () => props.disabled],
  () => scope.invalidate(), { flush: 'sync' });

async function check(): Promise<void> {
  const selected = channel.value;
  if (props.disabled || !canCheck.value || loading.value || (!props.timeout && (!selected || selected === 'inbox'))) return;
  const request = scope.begin(permission);
  if (!request) return;
  result.value = undefined;
  external.value = [];
  loading.value = true;
  try {
    // 场景目录分页返回。只在当前授权作用域内查找，同时匹配生产者与场景，避免同名场景误报。
    const size = 100;
    let total: number | undefined;
    for (let page = 1; ; page++) {
      const rows = await listNotificationProducerScenes(page, size, request.signal);
      if (!request.current()) return;
      total ??= rows.total;
      if (rows.page !== page || rows.pageSize !== size || rows.total !== total ||
        rows.items.length !== Math.min(size, total - (page - 1) * size)) {
        result.value = 'failed';
        return;
      }
      const match = rows.items.find(row => row.producerKey === 'workflow' && row.sceneKey === scene.value);
      if (match) {
        // 催办和升级取场景允许的全部工作流外发渠道，活动监听还须匹配节点指定的渠道。
        const allowed = match.allowedChannelKeys;
        if (!match.isEnabled) result.value = 'inactive';
        else if (props.timeout) {
          if (!allowed.includes('inbox')) result.value = 'noInbox';
          else {
            external.value = listenerChannels.filter(key => key !== 'inbox' && allowed.includes(key));
            result.value = external.value.length ? 'external' : 'inbox';
          }
        } else result.value = selected && allowed.includes('inbox') && allowed.includes(selected) ? 'allowed' : 'blocked';
        return;
      }
      if (page * size >= total) {
        result.value = 'missing';
        return;
      }
    }
  } catch {
    if (request.current()) result.value = 'failed';
  } finally {
    if (request.current()) loading.value = false;
    request.finish();
  }
}
</script>

<template>
  <div v-if="timeout || channel && channel !== 'inbox'" class="listener-route"
    :data-testid="timeout ? 'workflow-' + timeout + '-route' : 'workflow-listener-route'">
    <span>{{ t('workflowDesigner.listeners.scene') }} <code translate="no">{{ scene }}</code></span>
    <span v-if="!timeout">{{ t('workflowDesigner.listeners.template') }} <code translate="no">{{ scene }}.{{ channel }}</code></span>
    <template v-if="canCheck">
      <ElButton :disabled="disabled" :loading="loading" size="small" :data-testid="timeout ? 'workflow-' + timeout + '-check' : 'workflow-listener-check'" @click="check">
        {{ t('workflowDesigner.listeners.check') }}
      </ElButton>
      <span v-if="result === 'external'" role="status">
        {{ t('workflowDesigner.timeout.external') }}
        <span v-for="key in external" :key="key" class="route-template">
          {{ t(`workflowDesigner.listeners.${key}`) }} <code translate="no">{{ scene }}.{{ key }}</code>
        </span>
      </span>
      <span v-else-if="result === 'noInbox'" class="warning" role="status">{{ t('workflowDesigner.timeout.noInbox') }}</span>
      <span v-else-if="result" role="status" :class="{ warning: result !== 'allowed' && result !== 'inbox' }">{{ t(`workflowDesigner.listeners.${result}`) }}</span>
    </template>
  </div>
</template>

<style scoped>
.listener-route {
  grid-column: 1 / -1;
  display: flex;
  flex-wrap: wrap;
  gap: 6px 12px;
  align-items: center;
  padding: 10px;
  background: var(--el-fill-color-light);
  border-radius: 6px;
  font-size: 13px;
  overflow-wrap: anywhere;
}
.route-template { display: block; }
.listener-route code { user-select: all; }
.warning { color: var(--el-color-danger); }
</style>
