<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { isNavigationFailure, NavigationFailureType, useRoute, useRouter } from 'vue-router';
import { ElButton } from 'element-plus';
import { useAdminI18n } from '../i18n/adminI18n';
import { personalShortcutKey, personalShortcutLimit, readPersonalShortcuts, savePersonalShortcuts, type PersonalShortcutScope } from '../navigation/personal-shortcuts';

const props = defineProps<{ scope: PersonalShortcutScope; switching: boolean; navigation: readonly { routeName: string; title: string }[] }>();
const emit = defineEmits<{ navigate: [] }>();
const route = useRoute(), router = useRouter(), { t } = useAdminI18n();
const names = ref<string[]>([]);
const problem = ref<'shortcuts.readFailed' | 'shortcuts.unavailable' | 'shortcuts.limit' | 'shortcuts.navigationFailed'>();
const saving = ref(false);
const storageKey = computed(() => personalShortcutKey(props.scope));
let lifetime = new AbortController();
const allowed = computed(() => new Map(props.navigation.map(item => [item.routeName, item])));
const visible = computed(() => props.switching ? [] : names.value.flatMap(name => { const item = allowed.value.get(name); return item ? [item] : []; }));
const current = computed(() => !props.switching && typeof route.name === 'string' ? allowed.value.get(route.name) : undefined);
const pinned = computed(() => !!current.value && names.value.includes(current.value.routeName));
function reload(): boolean {
  problem.value = undefined;
  if (props.switching) { names.value = []; return false; }
  try {
    names.value = readPersonalShortcuts(localStorage, props.scope);
    return true;
  } catch {
    names.value = [];
    problem.value = 'shortcuts.readFailed';
    return false;
  }
}

function onStorage(event: StorageEvent): void {
  // clear() 的键为 null。事件可能延迟或乱序，只从当前身份对应的本地键重新读取。
  if (event.key === null || event.key === storageKey.value) reload();
}

watch([storageKey, () => props.switching, () => JSON.stringify([...allowed.value.keys()])], () => {
  lifetime.abort();
  lifetime = new AbortController();
  saving.value = false;
  reload();
}, { immediate: true, flush: 'sync' });
onMounted(() => window.addEventListener('storage', onStorage));
onBeforeUnmount(() => {
  lifetime.abort();
  window.removeEventListener('storage', onStorage);
});

async function toggle(): Promise<void> {
  const name = current.value?.routeName;
  if (!name || saving.value || problem.value === 'shortcuts.readFailed') return;
  const { signal } = lifetime;
  // 在等待其他标签页写完前固定用户点击的操作，避免把“收藏”颠倒为“取消”。
  const add = !pinned.value;
  const apply = () => {
    if (signal.aborted || current.value?.routeName !== name || !reload()) return;
    const next = names.value.filter(item => allowed.value.has(item));
    if (add === next.includes(name)) return;
    if (add && next.length >= personalShortcutLimit) { problem.value = 'shortcuts.limit'; return; }
    const routes = add ? [...next, name] : next.filter(item => item !== name);
    savePersonalShortcuts(localStorage, props.scope, routes, new Set(allowed.value.keys()));
    names.value = routes;
  };
  saving.value = true;
  try {
    if (navigator.locks?.request) await navigator.locks.request(storageKey.value, { signal }, apply);
    else apply();
  } catch {
    if (!signal.aborted) problem.value = 'shortcuts.unavailable';
  } finally {
    if (!signal.aborted) saving.value = false;
  }
}

async function navigate(name: string): Promise<void> {
  if (props.switching || !allowed.value.has(name) || !names.value.includes(name)) return;
  const { signal } = lifetime;
  try {
    const failure = await router.push({ name });
    if (signal.aborted) return;
    if (!failure || isNavigationFailure(failure, NavigationFailureType.duplicated)) emit('navigate');
  } catch {
    if (!signal.aborted) problem.value = 'shortcuts.navigationFailed';
  }
}
</script>
<template>
  <section class="personal-shortcuts" :aria-label="t('shortcuts.title')" data-testid="personal-shortcuts">
    <div class="shortcut-heading">
      <strong>{{ t('shortcuts.title') }}</strong>
      <ElButton v-if="problem === 'shortcuts.readFailed'" data-testid="shortcut-retry" @click="reload">{{ t('common.refresh') }}</ElButton>
      <ElButton v-else :disabled="!current || saving" data-testid="shortcut-toggle-current" @click="toggle">
        {{ t(pinned ? 'shortcuts.unpinCurrent' : 'shortcuts.pinCurrent') }}
      </ElButton>
    </div>
    <p>{{ t('shortcuts.localHint') }}</p>
    <div class="shortcut-links"><ElButton v-for="item in visible" :key="item.routeName" link type="primary" :data-shortcut-route="item.routeName" @click="navigate(item.routeName)">{{ item.title }}</ElButton></div>
    <p v-if="problem" role="alert">{{ t(problem) }}</p>
    <p v-else-if="!visible.length">{{ t('shortcuts.empty') }}</p>
  </section>
</template>
<style scoped>
.personal-shortcuts { margin: 12px 0; padding: 12px; border: 1px solid var(--art-card-border); border-radius: var(--art-radius); }
.shortcut-heading, .shortcut-links { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; }
.shortcut-heading { justify-content: space-between; }
.personal-shortcuts p { margin: 8px 0; font-size: 12px; }
.shortcut-links :deep(.el-button + .el-button) { margin-left: 0; }
</style>
