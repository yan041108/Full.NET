<script setup lang="ts">
import { onHide } from '@dcloudio/uni-app';
import { onBeforeUnmount, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import {
  isPhysicalAddress, isPhysicalOffer, isPhysicalOrder, isPhysicalQuote, isPhysicalRegion, isPhysicalSale, isPhysicalShipment,
  physicalMallPath, pointsList, type PhysicalOffer, type PhysicalOrder, type PhysicalQuote, type PhysicalSale, type PhysicalShipment
} from '@fullnet/client-contracts';
import { httpClient, identitySession } from '../../features/identity/application-session';
import { createIdempotencyKey } from '../../features/workflow/idempotency-key';

const props = defineProps<{ programId?: string }>();
const { t } = useI18n();
const view = ref<'catalog' | 'orders'>();
const page = ref(1);
const offers = ref<PhysicalOffer[]>([]);
const orders = ref<PhysicalOrder[]>([]);
const selected = ref<PhysicalOffer>();
const quote = ref<PhysicalQuote>();
const address = ref({ regionCode: '', recipient: '', phone: '', detail: '' });
const quantity = ref('1');
const order = ref<PhysicalOrder>();
const shipments = ref<PhysicalShipment[]>([]);
const sales = ref<PhysicalSale[]>([]);
const unit = ref('');
const saleKind = ref<'Cancel' | 'Return'>('Cancel');
const busy = ref(false);
const failed = ref(false);
let epoch = 0;
let lastSale: { order: string; unit: number; kind: string; key: string } | undefined;
const can = (permission: string) => identitySession.can(permission);
const api = <T,>(path: string, data?: object) =>
  httpClient.request<T>({ path: physicalMallPath + path, ...(data === undefined ? {} : { method: 'POST', data }) });

function clearCheckout() {
  selected.value = quote.value = undefined;
  address.value = { regionCode: '', recipient: '', phone: '', detail: '' };
  quantity.value = '1';
}
function clear() {
  epoch++;
  view.value = order.value = undefined;
  offers.value = orders.value = shipments.value = sales.value = [];
  clearCheckout();
  lastSale = undefined;
  busy.value = failed.value = false;
}
const unsubscribe = identitySession.subscribe(clear);
onHide(clear);
onBeforeUnmount(() => { clear(); unsubscribe(); });

async function perform(task: (stamp: number) => Promise<void>) {
  if (busy.value) return;
  const stamp = epoch;
  busy.value = true;
  failed.value = false;
  try { await task(stamp); } catch { if (stamp === epoch) failed.value = true; }
  finally { if (stamp === epoch) busy.value = false; }
}

function browse(next: 'catalog' | 'orders', index = 1) {
  if (!can(next === 'catalog' ? 'mall.physical_catalog.read' : 'mall.orders.read')) return;
  void perform(async stamp => {
    clearCheckout();
    order.value = undefined;
    if (next === 'catalog') {
      const result = pointsList(await api<unknown>('/catalog?page=' + index), isPhysicalOffer);
      if (stamp !== epoch) return;
      offers.value = result;
    } else {
      const result = pointsList(await api<unknown>('/orders?page=' + index), isPhysicalOrder);
      if (stamp !== epoch) return;
      orders.value = result;
    }
    view.value = next;
    page.value = index;
  });
}

function prepare(item: PhysicalOffer) {
  clearCheckout();
  selected.value = item;
}

function requestQuote() {
  const item = selected.value;
  const count = Number(quantity.value);
  const region = address.value.regionCode.trim().toUpperCase();
  if (!item || !props.programId || !can('mall.quotes.create') || !isPhysicalRegion(region)
      || !Number.isInteger(count) || count < 1 || count > item.maxQuantity) { failed.value = true; return; }
  void perform(async stamp => {
    const result = await api<unknown>('/quotes', { skuId: item.id, quantity: count, regionCode: region });
    if (stamp !== epoch) return;
    if (!isPhysicalQuote(result) || result.offer.id !== item.id || result.quantity !== count || result.programId !== props.programId)
      throw new Error('mall.physical_quote.invalid');
    address.value.regionCode = region;
    quote.value = result;
  });
}

function checkout() {
  const current = quote.value;
  const shipping = { ...address.value, recipient: address.value.recipient.trim(),
    phone: address.value.phone.trim(), detail: address.value.detail.trim() };
  if (!current?.eligible || !can('mall.orders.create') || !isPhysicalAddress(shipping)) { failed.value = true; return; }
  void perform(async stamp => {
    const result = await api<unknown>('/orders', {
      requestId: current.requestId, skuId: current.offer.id, programId: current.programId, version: current.offer.version,
      unitPrice: current.offer.unitPrice, quantity: current.quantity, address: shipping
    });
    if (stamp !== epoch) return;
    if (!isPhysicalOrder(result) || result.skuId !== current.offer.id || result.total !== current.total) throw new Error('mall.physical_order.invalid');
    clearCheckout();
    if (can('mall.orders.read')) {
      orders.value = [result, ...orders.value.filter(x => x.id !== result.id)];
      view.value = 'orders';
      order.value = result;
      shipments.value = [];
      sales.value = [];
    }
  });
}

async function loadOrder(id: string, stamp: number) {
  const [value, boxes, afterSales] = await Promise.all([
    api<unknown>('/orders/' + id), api<unknown>('/orders/' + id + '/shipments'), api<unknown>('/orders/' + id + '/after-sales')
  ]);
  if (stamp !== epoch || !can('mall.orders.read')) return;
  if (!isPhysicalOrder(value) || value.id !== id) throw new Error('mall.physical_order.invalid');
  order.value = value;
  shipments.value = pointsList(boxes, isPhysicalShipment);
  sales.value = pointsList(afterSales, isPhysicalSale);
  orders.value = orders.value.map(item => item.id === id ? value : item);
}

function open(row: PhysicalOrder) {
  if (can('mall.orders.read')) void perform(stamp => loadOrder(row.id, stamp));
}

function action(path: string, id: string, check: (result: unknown) => boolean) {
  void perform(async stamp => {
    if (!check(await api<unknown>(path, {}))) throw new Error('mall.physical_action.invalid');
    if (stamp === epoch) await loadOrder(id, stamp);
  });
}

function cancel(id: string) {
  if (!can('mall.orders.cancel')) return;
  uni.showModal({ content: t('physicalMall.cancelOrder'), success(result) {
    if (result.confirm && order.value?.id === id && can('mall.orders.cancel'))
      action('/orders/' + id + '/cancellations', id, isPhysicalOrder);
  } });
}
function sign(id: string, shipment: string) {
  if (!can('mall.orders.read')) return;
  uni.showModal({ content: t('physicalMall.sign'), success(result) {
    if (result.confirm && order.value?.id === id) action('/orders/' + id + '/shipments/' + shipment + '/receipts', id, isPhysicalShipment);
  } });
}
function submitSale() {
  const current = order.value;
  const number = Number(unit.value);
  const kind = saleKind.value;
  if (!current || !can('mall.physical_after_sales.create') || !Number.isInteger(number)
    || number < 1 || number > current.quantity) { failed.value = true; return; }
  const key = lastSale?.order === current.id && lastSale.unit === number && lastSale.kind === kind ? lastSale.key : createIdempotencyKey();
  lastSale = { order: current.id, unit: number, kind, key };
  void perform(async stamp => {
    const data = await api<unknown>('/orders/' + current.id + '/after-sales', { requestId: key, unitNumber: number, kind });
    if (!isPhysicalSale(data) || data.orderId !== current.id || data.unitNumber !== number) throw new Error('mall.physical_sale.invalid');
    if (stamp !== epoch) return;
    unit.value = '';
    await loadOrder(current.id, stamp);
  });
}
</script>

<template>
  <view class="physical-mall">
    <text class="physical-title">{{ t('physicalMall.title') }}</text>
    <view class="physical-actions">
      <button v-if="programId && can('mall.physical_catalog.read')" :disabled="busy" @click="browse('catalog')">{{ t('physicalMall.catalog') }}</button>
      <button v-if="can('mall.orders.read')" :disabled="busy" @click="browse('orders')">{{ t('physicalMall.orders') }}</button>
    </view>
    <text v-if="failed" role="alert">{{ t('physicalMall.failed') }}</text>
    <template v-if="view === 'catalog'">
      <view v-for="item in offers" :key="item.id" class="physical-item">
        <text>{{ item.title }} · {{ item.unitPrice }} · {{ t('physicalMall.available', { count: item.available }) }}</text>
        <button v-if="can('mall.quotes.create')" :disabled="busy || !item.available" @click="prepare(item)">{{ t('physicalMall.choose') }}</button>
      </view>
      <view v-if="selected" class="physical-item">
        <text>{{ selected.title }}</text>
        <template v-if="!quote">
          <label class="physical-field" data-testid="physical-quantity">
            <text>{{ t('physicalMall.quantity') }}</text>
            <input v-model="quantity" type="number" :aria-label="t('physicalMall.quantity')" />
          </label>
          <label class="physical-field" data-testid="physical-region">
            <text>{{ t('physicalMall.region') }}</text>
            <input v-model="address.regionCode" maxlength="24" :aria-label="t('physicalMall.region')" />
          </label>
          <button :disabled="busy" @click="requestQuote">{{ t('physicalMall.quote') }}</button>
        </template>
        <template v-else>
          <text>{{ t('physicalMall.total', { amount: quote.total, balance: quote.balance }) }}</text>
          <text>{{ t('physicalMall.shipping') }}</text>
          <template v-if="quote.eligible && can('mall.orders.create')">
            <label class="physical-field" data-testid="physical-recipient">
              <text>{{ t('physicalMall.recipient') }}</text>
              <input v-model="address.recipient" maxlength="60" :aria-label="t('physicalMall.recipient')" />
            </label>
            <label class="physical-field" data-testid="physical-phone">
              <text>{{ t('physicalMall.phone') }}</text>
              <input v-model="address.phone" maxlength="24" :aria-label="t('physicalMall.phone')" />
            </label>
            <label class="physical-field" data-testid="physical-address">
              <text>{{ t('physicalMall.address') }}</text>
              <input v-model="address.detail" maxlength="220" :aria-label="t('physicalMall.address')" />
            </label>
            <button :disabled="busy" @click="checkout">{{ t('physicalMall.checkout') }}</button>
          </template>
        </template>
      </view>
    </template>
    <template v-if="view === 'orders'">
      <view v-for="item in orders" :key="item.id" class="physical-item">
        <text>{{ item.id.slice(-8) }} · {{ item.total }} · {{ t('physicalMall.status.' + item.status) }}</text>
        <button :disabled="busy" @click="open(item)">{{ t('physicalMall.details') }}</button>
      </view>
      <view v-if="order" class="physical-item">
        <text>{{ order.id.slice(-8) }} · {{ t('physicalMall.status.' + order.status) }}</text>
        <button v-if="order.status === 'Pending' && can('mall.orders.cancel')" :disabled="busy" @click="cancel(order.id)">
          {{ t('physicalMall.cancelOrder') }}
        </button>
        <view v-for="shipment in shipments" :key="shipment.id" class="physical-item">
          <text>{{ shipment.carrier }} · {{ shipment.trackingNumber }} · {{ shipment.units.join(', ') }}</text>
          <button v-if="shipment.status === 'Shipped'" :disabled="busy" @click="sign(order.id, shipment.id)">
            {{ t('physicalMall.sign') }}
          </button>
        </view>
        <text v-for="sale in sales" :key="sale.id">{{ sale.unitNumber }} · {{ t('physicalMall.status.' + sale.status) }}</text>
        <view v-if="can('mall.physical_after_sales.create') && ['Ready','Completed'].includes(order.status)" class="physical-item">
          <label class="physical-field">
            <text>{{ t('physicalMall.unit') }}</text>
            <input v-model="unit" type="number" :aria-label="t('physicalMall.unit')" />
          </label>
          <view class="physical-actions">
            <button :class="{ chosen: saleKind === 'Cancel' }" @click="saleKind = 'Cancel'">{{ t('physicalMall.intercept') }}</button>
            <button :class="{ chosen: saleKind === 'Return' }" @click="saleKind = 'Return'">{{ t('physicalMall.return') }}</button>
          </view>
          <button :disabled="busy" @click="submitSale">{{ t('physicalMall.submitSale') }}</button>
        </view>
      </view>
    </template>
    <view v-if="view" class="physical-actions">
      <button v-if="page > 1" :disabled="busy" @click="browse(view, page - 1)">{{ t('mall.previous') }}</button>
      <button v-if="(view === 'catalog' ? offers.length : orders.length) === 20"
        :disabled="busy" @click="browse(view, page + 1)">{{ t('mall.next') }}</button>
    </view>
  </view>
</template>

<style scoped>
.physical-mall,.physical-item { display: grid; gap: 8px; }
.physical-title { font-weight: 600; }
.physical-actions { display: flex; flex-wrap: wrap; gap: 8px; }
.physical-field { display: grid; gap: 4px; min-width: 0; }
.chosen { border: 1px solid currentColor; font-weight: 600; }
.physical-item { padding: 10px 0; border-bottom: 1px solid var(--fullnet-color-border, #d9dde7); overflow-wrap: anywhere; }
input { padding: 6px 8px; border: 1px solid var(--fullnet-color-border, #d9dde7); border-radius: 4px; }
</style>
