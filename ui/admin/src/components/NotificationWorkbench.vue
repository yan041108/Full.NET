<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { ElButton, ElCard } from 'element-plus';
import { useAuthorizedViewScope } from '../composables/useAuthorizedViewScope';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { listMyHostAnnouncements } from '../api/my-host-announcements';
import { listMyWorkflowTodos } from '../api/workflow-todos';

const session = useSessionStore();
const router = useRouter();
const { t } = useAdminI18n();
const announcements = ref<Array<{ id: string; title: string }>>([]);
const todos = ref<Array<{ id: string; title: string }>>([]);
const unavailable = ref(false);
const canReadHostAnnouncements = computed(() => session.currentUser?.tenantId === null
  && session.can('notifications.announcements.received.read'));
const scope = useAuthorizedViewScope(session, reset, load);
watch(() => session.switching, switching => {
  scope.invalidate();
  if (!switching) void load();
}, { flush: 'sync' });

function reset(): void {
  announcements.value = [];
  todos.value = [];
  unavailable.value = false;
}

/** 各来源按权限独立查询，一处不可用仍保留其他结果。 */
async function load(): Promise<void> {
  if (session.switching) return;
  const current = scope.begin(canReadHostAnnouncements.value ? 'notifications.announcements.received.read' : 'workflow.todos.read');
  if (!current) return;
  const results = await Promise.allSettled([
    canReadHostAnnouncements.value
      ? listMyHostAnnouncements({ page: 1, pageSize: 5 }, current.signal) : Promise.resolve(undefined),
    session.can('workflow.todos.read')
      ? listMyWorkflowTodos({ page: 1, pageSize: 5 }, current.signal) : Promise.resolve(undefined)
  ]);
  current.finish();
  if (!current.current()) return;
  const [a, b] = results;
  if (a.status === 'fulfilled' && a.value) announcements.value = a.value.items;
  if (b.status === 'fulfilled' && b.value) todos.value = b.value.items.map(item => ({ id: item.id, title: item.businessTitle || item.nodeKey }));
  unavailable.value = results.some(result => result.status === 'rejected');
}
</script>

<template>
  <el-card v-if="!session.switching && (canReadHostAnnouncements || session.can('workflow.todos.read'))" class="notification-workbench">
    <h2>{{ t('inboxMessages.workbench') }}</h2>
    <p v-if="unavailable" role="status">{{ t('inboxMessages.workbenchUnavailable') }}</p>
    <div v-if="canReadHostAnnouncements">
      <el-button @click="router.push({ name: 'my-host-announcements' })">{{ t('inboxMessages.announcements') }}</el-button>
      <ul><li v-for="item in announcements" :key="item.id" translate="no">{{ item.title }}</li></ul>
    </div>
    <div v-if="session.can('workflow.todos.read')">
      <h3>{{ t('inboxMessages.todos') }}</h3>
      <ul><li v-for="item in todos" :key="item.id"><el-button @click="router.push({ name: 'workflow-todos', query: { resourceId: item.id } })">{{ item.title }}</el-button></li></ul>
    </div>
  </el-card>
</template>
