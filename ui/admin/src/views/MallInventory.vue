<script setup lang="ts">
import { ref, watch, onBeforeUnmount } from 'vue';
import { ElButton, ElCard, ElCheckbox, ElForm, ElFormItem, ElInput, ElInputNumber } from 'element-plus';
import { isPointsAmount, type MallInventory } from '@fullnet/client-contracts';
import { inventory, publishReading, reviseReading } from '../api/mall';
import { usePermission } from '../auth/permission';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';

const { can } = usePermission();
const { t } = useAdminI18n();
const session = useSessionStore();
const empty = () => ({ category: '', title: '', bodyText: '', price: '', capacity: 1 });
const form = ref(empty());
const rows = ref<MallInventory[]>([]);
const page = ref(1);
const busy = ref(false);
let epoch = 0;
let prior: { payload: string; key: string } | undefined;

async function load(index = 1, write?: () => Promise<unknown>) {
  if (busy.value || !can('mall.inventory.read')) return;
  const stamp = epoch;
  busy.value = true;
  try {
    if (write) {
      await write();
      if (stamp !== epoch) return;
      showSuccess(t('points.done'));
    }
    const result = await inventory(index);
    if (stamp === epoch) { rows.value = result; page.value = index; }
  } catch (error) {
    if (stamp === epoch) showProblem(error, t('points.failed'));
  } finally { if (stamp === epoch) busy.value = false; }
}

watch(() => [session.currentUser?.tenantId, session.currentUser?.sessionId, can('mall.inventory.read')], () => {
  epoch++;
  busy.value = false;
  prior = undefined;
  rows.value = [];
  form.value = empty();
  void load();
}, { immediate: true, flush: 'sync' });
onBeforeUnmount(() => { epoch++; });

function valid(price: string, capacity: number) {
  return isPointsAmount(price) && price !== '0' && Number.isSafeInteger(capacity) && capacity >= 0 && capacity <= 1000000000;
}
function publish() {
  if (!can('mall.inventory.publish')) return;
  const { category, title, bodyText, price, capacity } = form.value;
  if (!valid(price, capacity) || !category.trim() || !title.trim() || !bodyText.trim()) return showWarning(t('mall.invalid'));
  const input = { category: category.trim(), title: title.trim(), bodyText: bodyText.trim(), price, capacity };
  const payload = JSON.stringify(input);
  const requestId = prior?.payload === payload ? prior.key : crypto.randomUUID();
  prior = { payload, key: requestId };
  const stamp = epoch;
  void load(1, async () => {
    await publishReading({ ...input, requestId });
    if (stamp === epoch) { form.value = empty(); prior = undefined; }
  });
}
function save(row: MallInventory) {
  if (!can('mall.inventory.revise')) return;
  if (!valid(row.offer.price, row.capacity) || row.capacity < row.sold + row.reserved) return showWarning(t('mall.invalid'));
  void load(page.value, () => reviseReading(row));
}
</script>

<template>
  <ElCard class="mall-inventory" v-if="can('mall.inventory.read')">
    <template #header>
      <div class="bar"><strong>{{ t('mall.title') }}</strong><ElButton :loading="busy" @click="load(page)">{{ t('points.refresh') }}</ElButton></div>
    </template>
    <p>{{ t('mall.hint') }}</p>
    <ElForm v-if="can('mall.inventory.publish')" :disabled="busy" label-position="top" @submit.prevent="publish">
      <div class="fields">
        <ElFormItem :label="t('mall.category')"><ElInput v-model="form.category" maxlength="48" data-testid="mall-category" /></ElFormItem>
        <ElFormItem :label="t('mall.name')"><ElInput v-model="form.title" maxlength="100" data-testid="mall-name" /></ElFormItem>
        <ElFormItem :label="t('mall.price')"><ElInput v-model="form.price" maxlength="19" inputmode="numeric" data-testid="mall-price" /></ElFormItem>
        <ElFormItem :label="t('mall.capacity')"><ElInputNumber v-model="form.capacity" :min="0" :max="1000000000" :precision="0" /></ElFormItem>
      </div>
      <ElFormItem :label="t('mall.body')"><ElInput v-model="form.bodyText" type="textarea" maxlength="900" show-word-limit :rows="4" /></ElFormItem>
      <ElButton type="primary" native-type="submit">{{ t('mall.publish') }}</ElButton>
    </ElForm>
    <article v-for="row in rows" :key="row.offer.id">
      <strong>{{ row.offer.category }} · {{ row.offer.title }}</strong>
      <p>{{ t('mall.remaining') }} {{ row.offer.available }} · {{ t('mall.reserved') }} {{ row.reserved }} · {{ t('mall.sold') }} {{ row.sold }}</p>
      <ElForm label-position="top" class="fields" :disabled="busy || !can('mall.inventory.revise')" @submit.prevent="save(row)">
        <ElFormItem :label="t('mall.price')"><ElInput v-model="row.offer.price" maxlength="19" inputmode="numeric" /></ElFormItem>
        <ElFormItem :label="t('mall.capacity')"><ElInputNumber v-model="row.capacity" :min="row.reserved + row.sold" :max="1000000000" :precision="0" /></ElFormItem>
        <ElCheckbox v-model="row.offer.listed">{{ t('mall.listed') }}</ElCheckbox>
        <ElButton v-if="can('mall.inventory.revise')" native-type="submit">{{ t('mall.save') }}</ElButton>
      </ElForm>
    </article>
    <div class="bar">
      <ElButton v-if="page > 1" :disabled="busy" @click="load(page - 1)">{{ t('mall.previous') }}</ElButton>
      <ElButton v-if="rows.length === 20" :disabled="busy" @click="load(page + 1)">{{ t('mall.next') }}</ElButton>
    </div>
  </ElCard>
</template>

<style scoped>
.bar { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; }
.fields { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(190px, 100%), 1fr)); align-items: center; gap: 8px 16px; }
article { margin-top: 20px; padding-top: 20px; border-top: 1px solid var(--el-border-color-lighter); overflow-wrap: anywhere; }
p { color: var(--el-text-color-regular); }
</style>
