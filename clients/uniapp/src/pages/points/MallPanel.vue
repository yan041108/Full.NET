<script setup lang="ts">
import { onBeforeUnmount, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import {
  isMallAppeal, type MallAppeal,
  isMallOffer, isMallOrder, isMallQuote, pointsList, type MallOffer, type MallOrder, type MallQuote
} from '@fullnet/client-contracts';
import { httpClient, identitySession } from '../../features/identity/application-session';

const props = defineProps<{ programId?: string }>();
const { t } = useI18n();
const root = '/api/v1/mall';
const tab = ref<'catalog' | 'orders'>();
const page = ref(1);
const catalog = ref<MallOffer[]>([]);
const orders = ref<MallOrder[]>([]);
const quote = ref<MallQuote>();
const reading = ref<{ id: string; text: string }>();
const actions = {
  cancel: { from: 'Pending', path: 'cancellations', permission: 'mall.orders.cancel', results: ['Cancelling', 'Cancelled'] },
  open: { from: 'Unread', path: 'openings', permission: 'mall.readings.open', results: ['Completed'] },
  refund: { from: 'Unread', path: 'refunds', permission: 'mall.orders.refund', results: ['Refunding', 'Refunded'] }
};
type OrderAction = keyof typeof actions;
const confirmation = ref<{ id: string; action: OrderAction }>();
const appeal = ref<MallAppeal>();
const editing = ref<string>();
const reason = ref('');
function resetAppeal() {
  appeal.value = undefined;
  editing.value = undefined;
  reason.value = '';
}
const busy = ref(false);
const failed = ref(false);
let active = true;
function clear() {
  active = false;
  resetAppeal();
  confirmation.value = undefined;
  reading.value = quote.value = tab.value = undefined;
  catalog.value = [];
  orders.value = [];
}
const unsubscribe = identitySession.subscribe(clear);
onBeforeUnmount(() => { clear(); unsubscribe(); });

async function run(action: () => Promise<void>) {
  if (!active || busy.value) return;
  busy.value = true;
  failed.value = false;
  try { await action(); } catch { if (active) failed.value = true; }
  finally { busy.value = false; }
}

async function load(next: 'catalog' | 'orders', index: number) {
  if (!active || !identitySession.can('mall.' + next + '.read')) return;
  confirmation.value = undefined;
  resetAppeal();
  tab.value = next;
  page.value = index;
  quote.value = reading.value = undefined;
  catalog.value = [];
  orders.value = [];
  const list = await httpClient.request<unknown>({ path: root + '/' + next + '?page=' + index });
  if (!active) return;
  if (next === 'catalog') catalog.value = pointsList(list, isMallOffer);
  else orders.value = pointsList(list, isMallOrder);
}

function browse(next: 'catalog' | 'orders', index = 1) {
  void run(() => load(next, index));
}

function preview(item: MallOffer) {
  void run(async () => {
    quote.value = undefined;
    const result = await httpClient.request<unknown>({
      path: root + '/quotes', method: 'POST', data: { skuId: item.id, quantity: 1 }
    });
    if (!isMallQuote(result) || result.programId !== props.programId || result.offer.id !== item.id)
      throw new Error('mall.quote.invalid');
    if (active) quote.value = result;
  });
}

function submit() {
  const current = quote.value;
  if (!current?.eligible || !identitySession.can('mall.orders.create')) return;
  void run(async () => {
    // 重试沿用上次明确确认的价格版本及业务键，后台改价必须重新报价。
    const { offer, requestId, programId } = current;
    const result = await httpClient.request<unknown>({ path: root + '/orders', method: 'POST',
      data: { requestId, programId, skuId: offer.id, price: offer.price, version: offer.version, quantity: 1 } });
    if (!isMallOrder(result) || result.skuId !== offer.id || result.programId !== programId
      || result.price !== offer.price || result.version !== offer.version) throw new Error('mall.order.invalid');
    if (active) await load('orders', 1);
  });
}

function allowed(item: MallOrder, action: OrderAction) {
  const rule = actions[action];
  return item.status === rule.from && identitySession.can(rule.permission)
    && (action !== 'open' || identitySession.can('mall.readings.read'));
}

function readable(item: MallOrder) {
  return ['Completed', 'Appealed', 'AppealDenied'].includes(item.status) && identitySession.can('mall.readings.read');
}

function startAppeal(item: MallOrder) {
  resetAppeal();
  editing.value = item.id;
}

function checkAppeal(item: MallOrder, submit: boolean) {
  const text = reason.value.trim();
  if (submit && (editing.value !== item.id || !text || text.length > 240 || !identitySession.can('mall.appeals.create'))) return;
  void run(async () => {
    const path = root + '/orders/' + item.id + '/appeal';
    const result = await httpClient.request<unknown>(submit ? { path, method: 'POST', data: { reason: text } } : { path });
    if (!isMallAppeal(result) || result.orderId !== item.id || result.price !== item.price) throw new Error('mall.appeal.invalid');
    if (!active) return;
    resetAppeal();
    appeal.value = result;
    orders.value = orders.value.map(row => row.id === item.id ? { ...row, status: result.status } : row);
    if (reading.value?.id === item.id && !['Appealed', 'AppealDenied'].includes(result.status)) reading.value = undefined;
  });
}

async function read(item: MallOrder) {
  if (!readable(item)) return;
  reading.value = undefined;
  const result = await httpClient.request<{ text: string }>({ path: root + '/orders/' + item.id + '/reading' });
  if (typeof result?.text !== 'string') throw new Error('mall.reading.invalid');
  if (active) reading.value = { id: item.id, text: result.text };
}

function decide(item: MallOrder) {
  const choice = confirmation.value;
  if (!choice || choice.id !== item.id || !allowed(item, choice.action)) return;
  void run(async () => {
    const rule = actions[choice.action];
    const result = await httpClient.request<unknown>({ path: root + '/orders/' + item.id + '/' + rule.path, method: 'POST' });
    if (!isMallOrder(result) || result.id !== item.id || result.skuId !== item.skuId
      || result.programId !== item.programId || !rule.results.includes(result.status)) throw new Error('mall.order.invalid');
    if (!active) return;
    confirmation.value = undefined;
    orders.value = orders.value.map(row => row.id === result.id ? result : row);
    // 打开已提交后即使正文传输失败，也只能重新请求正文，不能再显示退分入口。
    if (choice.action === 'open') await read(result);
  });
}
</script>

<template>
  <view class="mall">
    <view class="toolbar">
      <button v-if="props.programId && identitySession.can('mall.catalog.read')" size="mini" :disabled="busy" @click="browse('catalog')">{{ t('mall.catalog') }}</button>
      <button v-if="identitySession.can('mall.orders.read')" size="mini" :disabled="busy" @click="browse('orders')">{{ t('mall.orders') }}</button>
    </view>
    <view v-if="tab" class="shelf">
      <view class="toolbar">
        <text class="heading">{{ t('mall.' + tab) }}</text>
        <button size="mini" :disabled="busy" @click="browse(tab, page)">{{ t('points.retry') }}</button>
      </view>
      <text v-if="failed">{{ t('mall.failed') }}</text>
      <text v-else-if="!busy && !catalog.length && !orders.length">{{ t('mall.empty') }}</text>
      <view v-for="item in catalog" :key="item.id" class="item">
        <text class="sub">{{ item.category }} · {{ t('mall.stock') }} {{ item.available }}</text>
        <view class="toolbar">
          <text>{{ item.title }} · {{ item.price }} {{ t('mall.unit') }}</text>
          <button v-if="identitySession.can('mall.quotes.create') && identitySession.can('points.wallets.read')" size="mini" :disabled="busy || !item.available" @click="preview(item)">{{ t('mall.preview') }}</button>
        </view>
        <view v-if="quote && quote.offer.id === item.id" class="detail">
          <text>{{ t('mall.price') }} {{ quote.offer.price }} · {{ t('points.available') }} {{ quote.balance }}</text>
          <text class="sub">{{ t('mall.terms') }}</text>
          <text v-if="!quote.eligible">{{ t('mall.ineligible') }}</text>
          <button v-else-if="identitySession.can('mall.orders.create') && identitySession.can('mall.orders.read') && identitySession.can('mall.readings.read') && identitySession.can('mall.readings.open')"
            :disabled="busy" class="buy" @click="submit">{{ t('mall.confirm') }} · {{ quote.offer.price }}</button>
        </view>
      </view>
      <view v-for="item in orders" :key="item.id" class="item">
        <text class="sub">{{ item.createdAtUtc.slice(0, 10) }} · {{ item.price }} {{ t('mall.unit') }} · {{ t('mall.' + item.status) }}</text>
        <view class="toolbar">
          <text>{{ item.title }}</text>
          <template v-if="confirmation?.id !== item.id">
            <button v-if="allowed(item, 'cancel')" size="mini" :disabled="busy"
              @click="confirmation = { id: item.id, action: 'cancel' }">{{ t('mall.cancel') }}</button>
            <button v-if="allowed(item, 'open')" size="mini" :disabled="busy"
              @click="confirmation = { id: item.id, action: 'open' }">{{ t('mall.open') }}</button>
            <button v-if="allowed(item, 'refund')" size="mini" :disabled="busy"
              @click="confirmation = { id: item.id, action: 'refund' }">{{ t('mall.refund') }}</button>
          </template>
          <button v-if="item.status === 'Completed' && identitySession.can('mall.appeals.create') && editing !== item.id"
            size="mini" :disabled="busy" @click="startAppeal(item)">{{ t('mall.appeal') }}</button>
          <button v-if="item.status.startsWith('Appeal')" size="mini" :disabled="busy"
            @click="checkAppeal(item, false)">{{ t('mall.progress') }}</button>
          <button v-if="readable(item)" size="mini" :disabled="busy"
            @click="run(() => read(item))">{{ t('mall.read') }}</button>
        </view>
        <view v-if="confirmation && confirmation.id === item.id" class="detail">
          <text>{{ t('mall.' + confirmation.action + 'Terms') }}</text>
          <view class="toolbar">
            <button size="mini" :disabled="busy" @click="confirmation = undefined">{{ t('mall.keep') }}</button>
            <button size="mini" :disabled="busy" @click="decide(item)">{{ t('mall.' + confirmation.action + 'Confirm') }}</button>
          </view>
        </view>
        <view v-if="editing === item.id" class="detail">
          <text class="sub">{{ t('mall.appealTerms') }}</text>
          <textarea v-model="reason" :maxlength="240" :disabled="busy" :placeholder="t('mall.reason')" class="reason" />
          <view class="toolbar">
            <button size="mini" :disabled="busy" @click="resetAppeal">{{ t('mall.back') }}</button>
            <button size="mini" :disabled="busy || !reason.trim()" @click="checkAppeal(item, true)">{{ t('mall.send') }}</button>
          </view>
        </view>
        <view v-if="appeal && appeal.orderId === item.id" class="detail">
          <text>{{ appeal.reason }}</text>
          <text v-if="appeal.reviewNote" class="sub">{{ t('mall.reply') }} · {{ appeal.reviewNote }}</text>
        </view>
        <text v-if="reading?.id === item.id" class="detail">{{ reading.text }}</text>
      </view>
      <view class="toolbar">
        <button v-if="page > 1" size="mini" :disabled="busy" @click="browse(tab, page - 1)">{{ t('points.previous') }}</button>
        <button v-if="orders.length === 20 || catalog.length === 20" size="mini" :disabled="busy" @click="browse(tab, page + 1)">{{ t('points.more') }}</button>
      </view>
    </view>
  </view>
</template>

<style scoped>
.mall { margin: 24rpx 0; color: #123b48; overflow-wrap: anywhere; }
.toolbar { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 14rpx; }
.toolbar button { margin: 0; color: #123b48; }
.shelf { margin-top: 16rpx; padding: 24rpx; border: 1px solid #cfe3de; border-radius: 18rpx; }
.heading { font-weight: 600; }
.item { margin-top: 18rpx; border-top: 1px solid #e1e9ec; padding-top: 16rpx; }
.sub { display: block; color: #506774; font-size: 24rpx; margin: 12rpx 0; }
.detail { display: block; margin-top: 18rpx; padding: 20rpx; white-space: pre-wrap; background: #eff7f5; }
.reason { width: 100%; height: 156rpx; margin-bottom: 16rpx; background: white; }
.buy { background: #116559; color: white; }
</style>
