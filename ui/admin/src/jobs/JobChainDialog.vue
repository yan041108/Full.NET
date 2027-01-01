<script setup lang="ts">
import { computed, ref } from 'vue';
import { ElButton, ElOption, ElSelect } from 'element-plus';
import { ArrowDown, ArrowUp, Delete } from '@element-plus/icons-vue';
import type { HostJobDefinition } from '@fullnet/client-contracts';
import ArtFormDialog from '../framework/art-design/components/ArtFormDialog.vue';
import { listHostJobDefinitions } from '../api/host-jobs';
import { useAdminI18n } from '../i18n/adminI18n';
import { useSessionStore } from '../auth/session';
import { useHostOperationScope } from '../composables/useHostOperationScope';

defineProps<{ saving: boolean }>();
const emit = defineEmits<{ cancel: []; submit: [jobs: HostJobDefinition[]] }>();
const { t } = useAdminI18n();
const session = useSessionStore();
const steps = ref<HostJobDefinition[]>([]);
const catalog = ref<HostJobDefinition[]>([]);
const available = computed(() => catalog.value.filter(job => job.isEnabled &&
  !steps.value.some(step => step.id === job.id)));
const page = ref(0);
const total = ref(0);
const loading = ref(false);
const failed = ref(false);
const size = 100;
const { canRead, begin } = useHostOperationScope(session, 'jobs.definitions.read', () => {
  steps.value = [];
  catalog.value = [];
  page.value = total.value = 0;
  loading.value = failed.value = false;
}, load);

// 按需读取已启用任务，保留选择顺序，目录翻页时不重复添加同一任务。
async function load(): Promise<void> {
  if (loading.value) return;
  const request = begin();
  if (!request) return;
  loading.value = true;
  failed.value = false;
  try {
    const result = await listHostJobDefinitions(page.value + 1, size, request.signal, { status: 'enabled' });
    if (!request.current()) return;
    catalog.value = [...new Map([...catalog.value, ...result.items].map(job => [job.id, job])).values()];
    page.value = result.page;
    total.value = result.total;
  } catch {
    if (request.current()) failed.value = true;
  } finally {
    if (request.current()) loading.value = false;
    request.finish();
  }
}

function append(id: string): void {
  const selected = available.value.find(job => job.id === id);
  if (selected && steps.value.length < 10) steps.value.push(selected);
}
function move(index: number, offset: number): void {
  const [job] = steps.value.splice(index, 1);
  if (job) steps.value.splice(index + offset, 0, job);
}
</script>

<template>
  <ArtFormDialog v-if="canRead && session.can('jobs.definitions.trigger')" :open="true" width="600px"
    :title="t('hostJobs.chain')" :saving="saving" :confirm-disabled="steps.length < 2"
    :confirm-label="t('hostJobs.chainStart', { count: steps.length })" :cancel-label="t('users.cancel')"
    confirm-test-id="job-chain-start" @cancel="emit('cancel')" @confirm="emit('submit', [...steps])">
    <div class="chain-editor">
      <p>{{ t('hostJobs.chainHint') }}</p>
      <ElSelect :model-value="''" filterable :placeholder="t('hostJobs.chainChoose')" :aria-label="t('hostJobs.chainChoose')"
        :disabled="saving || steps.length >= 10" :loading="loading" data-testid="job-chain-add" @change="append">
        <ElOption v-for="job in available" :key="job.id" :label="job.displayName + ' · ' + job.jobKey" :value="job.id" />
      </ElSelect>
      <ElButton v-if="failed || page * size < total" link type="primary" :loading="loading" @click="load">
        {{ failed ? t('hostJobs.refreshError') : t('hostJobs.moreOptions', { count: catalog.length, total }) }}
      </ElButton>
      <ol>
        <li v-for="(job, index) in steps" :key="job.id" data-testid="job-chain-step">
          <b>{{ index + 1 }}</b>
          <span>{{ job.displayName }}<small translate="no">{{ job.jobKey }}</small></span>
          <ElButton :icon="ArrowUp" :disabled="saving || index === 0" :aria-label="t('hostJobs.chainUp')"
            @click="move(index, -1)" />
          <ElButton :icon="ArrowDown" :disabled="saving || index === steps.length - 1" :aria-label="t('hostJobs.chainDown')"
            @click="move(index, 1)" />
          <ElButton :icon="Delete" :disabled="saving" :aria-label="t('hostJobs.chainRemove')" @click="steps.splice(index, 1)" />
        </li>
      </ol>
    </div>
  </ArtFormDialog>
</template>

<style scoped>
.chain-editor { display: grid; gap: 12px; min-width: 0; }
p, ol { margin: 0; padding: 0; }
p { line-height: 1.7; color: var(--el-text-color-regular); }
li { display: flex; align-items: center; gap: 6px; padding: 10px 0; border-bottom: 1px solid var(--el-border-color-lighter); }
li span { flex: 1; min-width: 0; overflow-wrap: anywhere; }
li small { display: block; color: var(--el-text-color-secondary); }
li b { background: var(--el-color-primary-light-9); color: var(--el-color-primary); border-radius: 50%; width: 26px; line-height: 26px; text-align: center; }
li .el-button { margin: 0; padding: 8px; }
</style>
