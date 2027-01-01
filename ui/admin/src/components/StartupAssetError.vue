<script setup lang="ts">
import { useAdminI18n } from '../i18n/adminI18n';

// 启动资源不可用时保留用户可控的恢复入口，不回显内部错误或反复自动刷新。
defineOptions({ inheritAttrs: false });
const { t } = useAdminI18n();
function reload(): void { globalThis.location.reload(); }
</script>

<template>
  <main class="session-boot session-recovery">
    <h1>{{ t('routeLoad.title') }}</h1>
    <p role="alert">{{ t('routeLoad.initial') }}</p>
    <button type="button" @click="reload">{{ t('routeLoad.retry') }}</button>
  </main>
</template>

<style scoped>
h1 { margin: 0; font-size: 1.4rem; }
p { max-width: 32em; line-height: 1.6; }
button { padding: 0.6rem 1rem; cursor: pointer; }
</style>
