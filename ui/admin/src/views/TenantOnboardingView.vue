<script setup lang="ts">
import { onMounted, ref } from 'vue';
import { ElAlert, ElButton, ElCard, ElDescriptions, ElDescriptionsItem, ElPagination, ElTag } from 'element-plus';
import { listHostTenants } from '../api/tenants';
import { useAdminI18n } from '../i18n/adminI18n';

defineOptions({ name: 'TenantOnboardingView' });

const tenants = ref<Awaited<ReturnType<typeof listHostTenants>>['items']>([]);
const loading = ref(false);
const { t } = useAdminI18n();
const failed = ref(false);
const page = ref(1);
const total = ref(0);

async function load(nextPage: number) {
  if (loading.value) return;
  loading.value = true;
  failed.value = false;
  try {
    const result = await listHostTenants(nextPage, 20);
    tenants.value = result.items;
    total.value = result.total;
    page.value = result.page;
  } catch {
    failed.value = true;
  } finally {
    loading.value = false;
  }
}
onMounted(() => load(1));
</script>

<template>
  <ElCard v-loading="loading">
    <template #header>
      <div class="view-header">
        <h1 data-route-heading tabindex="-1">{{ t('tenants.onboardingTitle') }}</h1>
        <ElButton :loading="loading" @click="load(page)">{{ t('common.refresh') }}</ElButton>
      </div>
    </template>
    <ElAlert v-if="failed" type="error" :closable="false" :title="t('common.loadFailed')" />
    <p v-else-if="!loading && !tenants.length">{{ t('tenants.emptyDirectory') }}</p>
    <div v-for="tenant in tenants" :key="tenant.id" class="tenant-row">
      <ElDescriptions :column="2" border>
        <ElDescriptionsItem :label="t('tenants.name')">{{ tenant.name }}</ElDescriptionsItem>
        <ElDescriptionsItem :label="t('tenants.identifier')">{{ tenant.identifier }}</ElDescriptionsItem>
        <ElDescriptionsItem :label="t('tenants.domain')">{{ tenant.domain }}</ElDescriptionsItem>
        <ElDescriptionsItem :label="t('users.status')">
          <ElTag :type="tenant.isActive ? 'success' : 'info'">
            {{ t(tenant.isActive ? 'tenants.active' : 'tenants.inactive') }}
          </ElTag>
        </ElDescriptionsItem>
      </ElDescriptions>
    </div>
    <ElPagination v-if="total > 20" layout="prev, pager, next" :total="total" :page-size="20"
      :current-page="page" :disabled="loading" @current-change="load" />
  </ElCard>
</template>

<style scoped>
.tenant-row {
  margin-bottom: 16px;
}
</style>
