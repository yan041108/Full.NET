<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { ElButton, ElOption, ElSelect } from 'element-plus';
import { Refresh } from '@element-plus/icons-vue';
import { useAdminI18n } from '../i18n/adminI18n';

const props = defineProps<{ busy: boolean; failed?: boolean; auto?: boolean }>();
const emit = defineEmits<{ refresh: [] }>();
const { t } = useAdminI18n();
const seconds = ref(props.auto ? 5 : 0);
const visible = ref(!document.hidden);
const onVisibility = () => { visible.value = !document.hidden; };
onMounted(() => document.addEventListener('visibilitychange', onVisibility));
onBeforeUnmount(() => document.removeEventListener('visibilitychange', onVisibility));

// 上一次请求完成后才开始下一轮倒计时。后台标签页、错误或组件销毁均停止轮询。
watch(() => props.failed, failed => { if (failed) seconds.value = 0; });
watch([seconds, visible, () => props.busy, () => props.failed], ([delay, active, busy, failed], _, cleanup) => {
  if (!delay || !active || busy || failed) return;
  const timer = window.setTimeout(() => emit('refresh'), delay * 1000);
  cleanup(() => window.clearTimeout(timer));
}, { immediate: true });
</script>

<template>
  <div class="job-refresh">
    <ElSelect v-model="seconds" :aria-label="t('hostJobs.refreshLive')" :disabled="failed"
      data-testid="job-refresh-interval">
      <ElOption :value="0" :label="t('hostJobs.manualRefresh')" />
      <ElOption v-for="value in [5, 15, 30, 60]" :key="value" :value="value"
        :label="t('hostJobs.refreshRate', { seconds: value })" />
    </ElSelect>
    <ElButton :icon="Refresh" :loading="busy" :aria-label="t('common.refresh')" :title="t('common.refresh')"
      data-testid="job-refresh-now" @click="emit('refresh')" />
  </div>
</template>

<style scoped>
.job-refresh { display: flex; gap: 8px; align-items: center; }
.job-refresh .el-select { width: 142px; }
</style>
