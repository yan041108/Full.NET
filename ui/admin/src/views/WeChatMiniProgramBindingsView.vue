<script setup lang="ts">
import { useNotificationProviderPage } from '../composables/useNotificationProviderPage';
import {
  ElAlert,
  ElButton,
  ElCard,
  ElPagination,
  ElTag
} from 'element-plus';
import { useAdminI18n } from '../i18n/adminI18n';
import { listWeChatMiniProgramBindings } from '../api/wechat-miniprogram-bindings';

defineOptions({ name: 'WeChatMiniProgramBindingsView' });

/** 首切片只提供绑定可观测与 AppId 核对；OpenId 交换与订阅登记由小程序端调用受保护 API 完成。 */
const { t } = useAdminI18n();
const { canRead, items, selected, page, pageSize, total, loading, unavailable, failed, load, selectItem } =
  useNotificationProviderPage('notifications.wechat_miniprogram_bindings.read', listWeChatMiniProgramBindings);

function statusText(key: string): string {
  switch (key) {
    case 'verified': return t('wechatMiniProgramBindings.verified');
    case 'revoked': return t('wechatMiniProgramBindings.revoked');
    case 'accepted': return t('wechatMiniProgramBindings.accepted');
    case 'rejected': return t('wechatMiniProgramBindings.rejected');
    default: return key;
  }
}

function subscriptionTagType(statusKey: string): 'success' | 'info' | 'warning' {
  if (statusKey === 'accepted') {
    return 'success';
  }
  if (statusKey === 'rejected') {
    return 'warning';
  }
  return 'info';
}
</script>

<template>
  <section v-if="canRead" class="wechat-miniprogram-bindings-view art-page-stack art-full-height" :aria-busy="loading">
    <header class="art-page-header">
      <h1>{{ t('wechatMiniProgramBindings.title') }}</h1>
      <p>{{ t('wechatMiniProgramBindings.caption') }}</p>
    </header>

    <ElAlert
      v-if="failed"
      type="error"
      :closable="false"
      show-icon
      :title="t('wechatMiniProgramBindings.loadFailed')"
    />

    <div v-if="unavailable" data-testid="wechat-miniprogram-bindings-unavailable">
      <ElAlert type="info" :closable="false" :title="t('wechatMiniProgramBindings.unavailable')" />
      <ElButton :loading="loading" @click="load()">{{ t('common.refresh') }}</ElButton>
    </div>
    <div v-else class="art-split-layout">
      <ElCard class="art-card-list" shadow="never">
        <template #header>
          <div class="bindings-heading">
            <h2>{{ t('wechatMiniProgramBindings.listTitle') }}</h2>
            <ElButton data-testid="wechat-miniprogram-bindings-refresh" :loading="loading" @click="load()">
              {{ t('common.refresh') }}
            </ElButton>
          </div>
        </template>
        <div v-if="loading" class="art-muted">{{ t('common.loading') }}</div>
        <div v-else-if="!failed && items.length === 0" class="art-muted" data-testid="wechat-miniprogram-bindings-empty">
          {{ t('wechatMiniProgramBindings.empty') }}
        </div>
        <ul v-else-if="items.length" class="art-list">
          <li v-for="item in items" :key="item.id">
            <button
              type="button"
              data-testid="wechat-miniprogram-bindings-item"
              :class="{ 'is-active': selected?.id === item.id }"
              :aria-pressed="selected?.id === item.id"
              @click="selectItem(item)"
            >
              <strong>{{ item.appId }}</strong>
              <span>{{ item.openIdMask }}</span>
            </button>
          </li>
        </ul>
        <ElPagination
          v-if="total > pageSize"
          layout="prev, pager, next"
          :total="total"
          :page-size="pageSize"
          :current-page="page"
          @current-change="(value: number) => load(value)"
        />
      </ElCard>

      <ElCard v-if="selected" class="art-card-detail" shadow="never" data-testid="wechat-miniprogram-bindings-detail">
        <template #header>
          <span>{{ t('wechatMiniProgramBindings.detailTitle') }}</span>
        </template>
        <dl class="art-detail-grid">
          <dt>{{ t('wechatMiniProgramBindings.fieldAppId') }}</dt>
          <dd data-testid="wechat-miniprogram-bindings-app-id">{{ selected.appId }}</dd>
          <dt>{{ t('wechatMiniProgramBindings.fieldOpenId') }}</dt>
          <dd>{{ selected.openIdMask }}</dd>
          <dt>{{ t('wechatMiniProgramBindings.fieldStatus') }}</dt>
          <dd>
            <ElTag>{{ statusText(selected.verificationStatusKey) }}</ElTag>
          </dd>
        </dl>
        <section>
          <h3>{{ t('wechatMiniProgramBindings.subscriptionsTitle') }}</h3>
          <p>{{ t('wechatMiniProgramBindings.subscriptionHint') }}</p>
          <p v-if="selected.subscriptions.length === 0" class="art-muted">
            {{ t('wechatMiniProgramBindings.subscriptionsEmpty') }}
          </p>
          <ul v-else class="art-list">
            <li v-for="subscription in selected.subscriptions" :key="subscription.templateId">
              <span>{{ subscription.templateId }}</span>
              <ElTag :type="subscriptionTagType(subscription.statusKey)">
                {{ statusText(subscription.statusKey) }}
              </ElTag>
            </li>
          </ul>
        </section>
      </ElCard>
    </div>
  </section>
</template>

<style scoped>
.bindings-heading {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}

.bindings-heading h2 {
  margin: 0;
  font-size: 16px;
}

.wechat-miniprogram-bindings-view {
  overflow: auto;
  overflow-wrap: anywhere;
}

.art-card-list, .art-card-detail, .art-list button {
  min-width: 0;
  max-width: 100%;
}

@media (max-width: 760px) {
  .art-split-layout {
    display: flex;
    flex-direction: column;
  }

  .art-card-list, .art-card-detail {
    flex: none;
    width: 100%;
  }
}
</style>
