<script setup lang="ts">
import { onBeforeUnmount, ref, watch } from 'vue';
import { ElButton, ElCard, ElCheckbox, ElForm, ElFormItem, ElInput, ElOption, ElSelect } from 'element-plus';
import {
  isPhysicalAddress, isPhysicalOffer, isPhysicalOrder, isPhysicalRegion, isPhysicalSale, isPhysicalShipment,
  isPhysicalStockAudit, isPhysicalWarehouse, isPointsAmount, isPointsId, pointsList,
  type PhysicalAddress, type PhysicalOffer, type PhysicalOrder, type PhysicalSale, type PhysicalStockAudit, type PhysicalWarehouse
} from '@fullnet/client-contracts';
import { requestPhysicalMall as api } from '../api/mall-physical';
import { usePermission } from '../auth/permission';
import { useSessionStore } from '../auth/session';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';
import { useAdminI18n } from '../i18n/adminI18n';

const { can } = usePermission();
const { t } = useAdminI18n();
const session = useSessionStore();
const warehouses = ref<PhysicalWarehouse[]>([]);
const offers = ref<PhysicalOffer[]>([]);
const orders = ref<PhysicalOrder[]>([]);
const sales = ref<PhysicalSale[]>([]);
const stockAudit = ref<PhysicalStockAudit>();
const warehousePage = ref(1);
const orderPage = ref(1);
const inventoryPage = ref(1);
const salePage = ref(1);
const activeWarehouse = ref('');
const order = ref<PhysicalOrder>();
const address = ref<PhysicalAddress>();
let revealTimer: ReturnType<typeof setTimeout> | undefined;
const busy = ref(false);
const warehouseForm = ref({ code: '', regionCode: '', operatorId: '' });
const skuForm = ref({ warehouseId: '', title: '', unitPrice: '', capacity: '5', maxQuantity: '1' });
const revise = ref<{ offer: PhysicalOffer; unitPrice: string; capacity: string; listed: boolean }>();
const delivery = ref({ carrier: '', trackingNumber: '', units: '' });
const reviewing = ref<PhysicalSale>();
const decision = ref({ disposition: 'Rejected', receiptRef: '' });
let epoch = 0;
const retries = new Map<string, { content: string; id: string }>();
const orderState = (state: PhysicalOrder['status']) => t(`physicalMall.status.${state}`);
const saleState = (state: PhysicalSale['status']) => t(`physicalMall.status.${state}`);
const saleKind = (kind: PhysicalSale['kind']) => t(`physicalMall.kind.${kind}`);

function closeAddress() {
  clearTimeout(revealTimer);
  address.value = undefined;
}
function resetOrder() {
  closeAddress();
  order.value = undefined;
  sales.value = [];
  salePage.value = 1;
  reviewing.value = undefined;
  delivery.value = { carrier: '', trackingNumber: '', units: '' };
  decision.value = { disposition: 'Rejected', receiptRef: '' };
}
function reset() {
  epoch++;
  busy.value = false;
  warehouses.value = offers.value = orders.value = [];
  activeWarehouse.value = '';
  warehouseForm.value = { code: '', regionCode: '', operatorId: '' };
  skuForm.value = { warehouseId: '', title: '', unitPrice: '', capacity: '5', maxQuantity: '1' };
  revise.value = undefined;
  stockAudit.value = undefined;
  retries.clear();
  resetOrder();
}

async function run(action: (stamp: number) => Promise<void>) {
  if (busy.value) return;
  const stamp = epoch;
  busy.value = true;
  try { await action(stamp); } catch (error) { if (stamp === epoch) showProblem(error, t('points.failed')); }
  finally { if (stamp === epoch) busy.value = false; }
}
function keyFor(scope: string, input: object) {
  const content = JSON.stringify(input);
  const prior = retries.get(scope);
  if (prior?.content === content) return prior.id;
  const id = crypto.randomUUID();
  retries.set(scope, { content, id });
  return id;
}

async function loadWarehouses(index: number, stamp: number) {
  const route = can('mall.warehouses.manage') ? '/warehouses' : can('mall.shipments.create') ? '/my-warehouses'
    : can('mall.physical_after_sales.approve') ? '/review-warehouses' : undefined;
  if (!route) return;
  const data = pointsList(await api(route + '?page=' + index), isPhysicalWarehouse);
  if (stamp === epoch) { warehouses.value = data; warehousePage.value = index; }
}
async function loadInventory(index: number, stamp: number) {
  if (!can('mall.inventory.read')) return;
  const data = pointsList(await api('/inventory?page=' + index), isPhysicalOffer);
  if (stamp === epoch) { offers.value = data; inventoryPage.value = index; }
}
async function loadOrders(index: number, stamp: number) {
  const id = activeWarehouse.value;
  if (!id) return;
  const route = can('mall.shipments.create') ? '/orders' : can('mall.physical_after_sales.approve') ? '/review-orders' : undefined;
  if (!route) return;
  const data = pointsList(await api('/warehouses/' + id + route + '?page=' + index), isPhysicalOrder);
  if (stamp !== epoch || activeWarehouse.value !== id) return;
  orders.value = data;
  orderPage.value = index;
}
function reload() {
  void run(async stamp => {
    await Promise.all([loadWarehouses(1, stamp), loadInventory(1, stamp)]);
  });
}
watch(() => [session.currentUser?.tenantId, session.currentUser?.sessionId, can('mall.warehouses.manage'),
  can('mall.inventory.read'), can('mall.shipments.create'), can('mall.physical_after_sales.approve')],
() => { reset(); reload(); }, { immediate: true, flush: 'sync' });
onBeforeUnmount(reset);

function selectWarehouse() {
  resetOrder();
  orders.value = [];
  orderPage.value = 1;
  void run(stamp => loadOrders(1, stamp));
}
function addWarehouse() {
  const input = {
    code: warehouseForm.value.code.trim().toUpperCase(), regionCode: warehouseForm.value.regionCode.trim().toUpperCase(),
    operatorId: warehouseForm.value.operatorId.trim()
  };
  if (!can('mall.warehouses.manage') || !isPhysicalRegion(input.code) || !isPhysicalRegion(input.regionCode)
      || !isPointsId(input.operatorId)) return showWarning(t('mall.invalid'));
  void run(async stamp => {
    const result = await api('/warehouses', input);
    if (!isPhysicalWarehouse(result)) throw new TypeError('mall.warehouse.invalid');
    if (stamp !== epoch) return;
    skuForm.value.warehouseId = result.id;
    warehouseForm.value = { code: '', regionCode: '', operatorId: '' };
    await loadWarehouses(1, stamp);
  });
}
function stock(capacity: string, price: string) {
  return /^\d{1,10}$/.test(capacity) && Number(capacity) <= 1000000000 && isPointsAmount(price) && price !== '0';
}
function publish() {
  const form = skuForm.value;
  const input = { warehouseId: form.warehouseId.trim(), title: form.title.trim(), unitPrice: form.unitPrice.trim(),
    capacity: Number(form.capacity), maxQuantity: Number(form.maxQuantity) };
  if (!can('mall.physical_skus.publish') || !isPointsId(input.warehouseId) || !input.title
      || !stock(form.capacity, input.unitPrice) || !Number.isInteger(input.maxQuantity) || input.maxQuantity < 1 || input.maxQuantity > 20)
    return showWarning(t('mall.invalid'));
  void run(async stamp => {
    const result = await api('/inventory', { ...input, requestId: keyFor('publish', input) });
    if (!isPhysicalOffer(result)) throw new TypeError('mall.physical_offer.invalid');
    if (stamp !== epoch) return;
    retries.delete('publish');
    skuForm.value = { ...skuForm.value, title: '', unitPrice: '', capacity: '5', maxQuantity: '1' };
    await loadInventory(1, stamp);
    if (stamp === epoch) showSuccess(t('points.done'));
  });
}
function beginRevision(item: PhysicalOffer) {
  revise.value = { offer: item, unitPrice: item.unitPrice, capacity: '', listed: item.listed };
}
function reconcile(item: PhysicalOffer) {
  if (!can('mall.physical_inventory.reconcile')) return;
  void run(async stamp => {
    stockAudit.value = undefined;
    const data = await api('/warehouses/' + item.warehouseId + '/inventory/' + item.id + '/reconciliation');
    if (!isPhysicalStockAudit(data) || data.skuId !== item.id) throw new TypeError('mall.physical_stock.invalid');
    if (stamp === epoch && can('mall.physical_inventory.reconcile')) stockAudit.value = data;
  });
}
function saveRevision() {
  const form = revise.value;
  if (!form || !can('mall.physical_skus.revise') || !stock(form.capacity, form.unitPrice)) return showWarning(t('mall.invalid'));
  void run(async stamp => {
    const result = await api('/inventory/' + form.offer.id + '/revisions',
      { price: form.unitPrice, capacity: Number(form.capacity), listed: form.listed, version: form.offer.version });
    if (!isPhysicalOffer(result) || result.id !== form.offer.id) throw new TypeError('mall.physical_offer.invalid');
    if (stamp !== epoch) return;
    revise.value = undefined;
    await loadInventory(inventoryPage.value, stamp);
  });
}
function openOrder(row: PhysicalOrder) {
  resetOrder();
  order.value = row;
  if (can('mall.physical_after_sales.approve')) void run(stamp => loadSales(1, stamp));
}
async function loadSales(index: number, stamp: number) {
  const id = order.value?.id;
  if (!id || !can('mall.physical_after_sales.approve')) return;
  const data = pointsList(await api('/warehouses/' + activeWarehouse.value + '/orders/' + id + '/after-sales?page=' + index),
    isPhysicalSale);
  if (stamp === epoch && order.value?.id === id) { sales.value = data; salePage.value = index; }
}
function reveal() {
  const id = order.value?.id;
  if (!id || !can('mall.addresses.reveal')) return;
  void run(async stamp => {
    closeAddress();
    const value = await api('/warehouses/' + activeWarehouse.value + '/orders/' + id + '/address-accesses', {});
    if (!isPhysicalAddress(value)) throw new TypeError('mall.address.invalid');
    if (stamp === epoch && order.value?.id === id && can('mall.addresses.reveal')) {
      address.value = value;
      revealTimer = setTimeout(closeAddress, 30000);
    }
  });
}
function ship() {
  const current = order.value;
  const form = delivery.value;
  if (!current || !can('mall.shipments.create') || current.status !== 'Ready') return;
  const units = form.units.split(',').map(x => Number(x.trim()));
  const input = { carrier: form.carrier.trim().toUpperCase(), trackingNumber: form.trackingNumber.trim(), units };
  if (!isPhysicalRegion(input.carrier) || !/^[A-Za-z0-9_-]{1,64}$/.test(input.trackingNumber)
    || units.some(x => !Number.isInteger(x) || x < 1 || x > current.quantity) || new Set(units).size !== units.length)
    return showWarning(t('mall.invalid'));
  void run(async stamp => {
    const result = await api('/warehouses/' + activeWarehouse.value + '/orders/' + current.id + '/shipments',
      { ...input, requestId: keyFor('ship-' + current.id, input) });
    if (!isPhysicalShipment(result)) throw new TypeError('mall.physical_shipment.invalid');
    if (stamp !== epoch || order.value?.id !== current.id) return;
    retries.delete('ship-' + current.id);
    delivery.value = { carrier: '', trackingNumber: '', units: '' };
    closeAddress();
    showSuccess(t('points.done'));
  });
}
function approve() {
  const item = reviewing.value;
  if (!item || !can('mall.physical_after_sales.approve') || !/^[A-Za-z0-9_-]{1,64}$/.test(decision.value.receiptRef))
    return showWarning(t('mall.invalid'));
  void run(async stamp => {
    const result = await api('/warehouses/' + activeWarehouse.value + '/after-sales/' + item.id + '/decisions', decision.value);
    if (!isPhysicalSale(result) || result.id !== item.id) throw new TypeError('mall.physical_sale.invalid');
    if (stamp !== epoch) return;
    reviewing.value = undefined;
    await loadSales(salePage.value, stamp);
  });
}
</script>

<template>
  <ElCard class="physical-desk">
    <template #header><div class="physical-actions"><strong>{{ t('physicalMall.title') }}</strong>
      <ElButton :loading="busy" @click="reload">{{ t('points.refresh') }}</ElButton></div></template>
    <ElForm v-if="can('mall.warehouses.manage')" label-position="top" :disabled="busy" @submit.prevent="addWarehouse">
      <div class="physical-fields">
        <ElFormItem :label="t('physicalMall.warehouse')"><ElInput v-model="warehouseForm.code" maxlength="24" /></ElFormItem>
        <ElFormItem :label="t('physicalMall.region')"><ElInput v-model="warehouseForm.regionCode" maxlength="24" /></ElFormItem>
        <ElFormItem :label="t('physicalMall.operator')"><ElInput v-model="warehouseForm.operatorId" maxlength="36" /></ElFormItem>
      </div>
      <ElButton native-type="submit">{{ t('physicalMall.addWarehouse') }}</ElButton>
    </ElForm>
    <ElForm v-if="can('mall.physical_skus.publish')" label-position="top" :disabled="busy" @submit.prevent="publish">
      <div class="physical-fields">
        <ElFormItem :label="t('physicalMall.warehouseId')"><ElInput v-model="skuForm.warehouseId" maxlength="36" /></ElFormItem>
        <ElFormItem :label="t('mall.name')"><ElInput v-model="skuForm.title" maxlength="100" /></ElFormItem>
        <ElFormItem :label="t('mall.price')"><ElInput v-model="skuForm.unitPrice" maxlength="19" /></ElFormItem>
        <ElFormItem :label="t('mall.capacity')"><ElInput v-model="skuForm.capacity" inputmode="numeric" /></ElFormItem>
        <ElFormItem :label="t('physicalMall.limit')"><ElInput v-model="skuForm.maxQuantity" inputmode="numeric" /></ElFormItem>
      </div>
      <ElButton type="primary" native-type="submit">{{ t('mall.publish') }}</ElButton>
    </ElForm>
    <div v-for="item in offers" :key="item.id" class="physical-actions">
      <span>{{ item.title }} · {{ item.unitPrice }} · {{ t('mall.remaining') }} {{ item.available }}</span>
      <ElButton v-if="can('mall.physical_skus.revise')" :disabled="busy" @click="beginRevision(item)">{{ t('mall.save') }}</ElButton>
      <ElButton v-if="can('mall.physical_inventory.reconcile')" :disabled="busy" @click="reconcile(item)">
        {{ t('physicalMall.reconcile') }}</ElButton>
    </div>
    <p v-if="stockAudit" role="status">
      {{ t(stockAudit.balanced ? 'physicalMall.balanced' : 'physicalMall.mismatch') }} ·
      {{ t('mall.reserved') }} {{ stockAudit.reserved }}/{{ stockAudit.reservedFromOrders }} ·
      {{ t('mall.sold') }} {{ stockAudit.sold }}/{{ stockAudit.soldFromOrders }} ·
      {{ t('physicalMall.damaged') }} {{ stockAudit.damaged }}/{{ stockAudit.damagedFromOrders }}
    </p>
    <ElForm v-if="revise" label-position="top" :disabled="busy" @submit.prevent="saveRevision">
      <div class="physical-fields">
        <ElFormItem :label="t('mall.price')"><ElInput v-model="revise.unitPrice" maxlength="19" /></ElFormItem>
        <ElFormItem :label="t('mall.capacity')"><ElInput v-model="revise.capacity" inputmode="numeric" /></ElFormItem>
        <ElCheckbox v-model="revise.listed">{{ t('mall.listed') }}</ElCheckbox>
      </div>
      <ElButton native-type="submit">{{ t('mall.save') }}</ElButton>
    </ElForm>
    <div class="physical-actions">
      <ElButton v-if="inventoryPage > 1" :disabled="busy" @click="run(stamp => loadInventory(inventoryPage - 1, stamp))">{{ t('mall.previous') }}</ElButton>
      <ElButton v-if="offers.length === 20" :disabled="busy" @click="run(stamp => loadInventory(inventoryPage + 1, stamp))">{{ t('mall.next') }}</ElButton>
    </div>
    <section v-if="warehouses.length">
      <div class="physical-actions">
        <ElSelect v-model="activeWarehouse" :disabled="busy" :placeholder="t('physicalMall.warehouse')" @change="selectWarehouse">
          <ElOption v-for="row in warehouses" :key="row.id" :label="row.code + ' · ' + row.regionCode" :value="row.id" />
        </ElSelect>
        <ElButton v-if="activeWarehouse && can('mall.physical_skus.publish')" @click="skuForm.warehouseId = activeWarehouse">
          {{ t('physicalMall.useWarehouse') }}</ElButton>
        <ElButton v-if="warehousePage > 1" :disabled="busy" @click="run(stamp => loadWarehouses(warehousePage - 1, stamp))">{{ t('mall.previous') }}</ElButton>
        <ElButton v-if="warehouses.length === 20" :disabled="busy" @click="run(stamp => loadWarehouses(warehousePage + 1, stamp))">{{ t('mall.next') }}</ElButton>
      </div>
      <div v-for="row in orders" :key="row.id" class="physical-actions">
        <span>{{ row.id.slice(-8) }} · {{ row.quantity }} · {{ orderState(row.status) }}</span>
        <ElButton :disabled="busy" @click="openOrder(row)">{{ t('physicalMall.inspect') }}</ElButton>
      </div>
      <div class="physical-actions">
        <ElButton v-if="orderPage > 1" :disabled="busy" @click="run(stamp => loadOrders(orderPage - 1, stamp))">{{ t('mall.previous') }}</ElButton>
        <ElButton v-if="orders.length === 20" :disabled="busy" @click="run(stamp => loadOrders(orderPage + 1, stamp))">{{ t('mall.next') }}</ElButton>
      </div>
    </section>
    <section v-if="order">
      <div class="physical-actions">
        <strong>{{ order.id.slice(-8) }}</strong>
        <ElButton v-if="order.status === 'Ready' && can('mall.addresses.reveal')" :disabled="busy" @click="reveal">
          {{ t('physicalMall.reveal') }}</ElButton>
        <ElButton v-if="address" @click="closeAddress">{{ t('physicalMall.hide') }}</ElButton>
      </div>
      <p v-if="address">{{ address.recipient }} · {{ address.phone }} · {{ address.regionCode }} {{ address.detail }}</p>
      <ElForm v-if="order.status === 'Ready' && can('mall.shipments.create')" label-position="top" :disabled="busy" @submit.prevent="ship">
        <div class="physical-fields">
          <ElFormItem :label="t('physicalMall.carrier')"><ElInput v-model="delivery.carrier" maxlength="24" /></ElFormItem>
          <ElFormItem :label="t('physicalMall.track')"><ElInput v-model="delivery.trackingNumber" maxlength="64" /></ElFormItem>
          <ElFormItem :label="t('physicalMall.units')"><ElInput v-model="delivery.units" maxlength="100" /></ElFormItem>
        </div>
        <ElButton type="primary" native-type="submit">{{ t('physicalMall.ship') }}</ElButton>
      </ElForm>
      <div v-for="sale in sales" :key="sale.id" class="physical-actions">
        <span>{{ sale.unitNumber }} · {{ saleKind(sale.kind) }} · {{ saleState(sale.status) }}</span>
        <ElButton v-if="sale.status === 'Pending' && can('mall.physical_after_sales.approve')" :disabled="busy"
          @click="reviewing = sale; decision = { disposition: 'Rejected', receiptRef: '' }">{{ t('physicalMall.review') }}</ElButton>
      </div>
      <div class="physical-actions">
        <ElButton v-if="salePage > 1" :disabled="busy" @click="run(stamp => loadSales(salePage - 1, stamp))">{{ t('mall.previous') }}</ElButton>
        <ElButton v-if="sales.length === 20" :disabled="busy" @click="run(stamp => loadSales(salePage + 1, stamp))">{{ t('mall.next') }}</ElButton>
      </div>
      <ElForm v-if="reviewing" :disabled="busy" label-position="top" @submit.prevent="approve">
        <div class="physical-fields">
          <ElFormItem :label="t('physicalMall.review')">
            <ElSelect v-model="decision.disposition">
              <ElOption :label="t('physicalMall.disposition.Rejected')" value="Rejected" />
              <ElOption v-if="reviewing.kind === 'Cancel'" :label="t('physicalMall.disposition.Intercepted')" value="Intercepted" />
              <ElOption v-if="reviewing.kind === 'Return'" :label="t('physicalMall.disposition.Resellable')" value="Resellable" />
              <ElOption v-if="reviewing.kind === 'Return'" :label="t('physicalMall.disposition.Damaged')" value="Damaged" />
            </ElSelect>
          </ElFormItem>
          <ElFormItem :label="t('physicalMall.proof')"><ElInput v-model.trim="decision.receiptRef" maxlength="64" /></ElFormItem>
        </div>
        <ElButton native-type="submit">{{ t('mall.save') }}</ElButton>
      </ElForm>
    </section>
  </ElCard>
</template>

<style scoped>
.physical-desk :deep(.el-card__body), section { display: grid; gap: 12px; }
.physical-actions { display: flex; align-items: center; flex-wrap: wrap; gap: 8px 12px; }
.physical-actions .el-select { width: min(340px, 100%); }
.physical-fields { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(190px, 100%), 1fr)); gap: 8px 16px; }
section { border-top: 1px solid var(--el-border-color-lighter); padding-top: 12px; }
p { overflow-wrap: anywhere; }
</style>
