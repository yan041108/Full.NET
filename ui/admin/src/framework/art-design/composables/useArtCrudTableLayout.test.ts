import { defineComponent, h, nextTick } from 'vue';
import { mount, flushPromises } from '@vue/test-utils';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { useArtCrudTableLayout } from './useArtCrudTableLayout';
import { ElCard } from 'element-plus';
import { useAdminI18n } from '../../../i18n/adminI18n';

describe('CRUD 分页补标的根节点', () => {
  afterEach(() => vi.useRealTimers());

  it.each([false, true])('在原生或组件容器内完成异步补标，组件 ref=%s', async componentRef => {
    const i18n = useAdminI18n(); const prior = i18n.locale.value;
    i18n.setLocale('zh-CN');
    vi.useFakeTimers();
    const Card = defineComponent({ setup: (_, { slots }) => () => h('div', slots.default?.()) });
    const View = defineComponent({
      setup() {
        const { tableMainRef } = useArtCrudTableLayout();
        const content = () => h('div', { class: 'el-pagination' }, h('input', { class: 'el-select__input' }));
        return () => componentRef
          ? h(Card, { ref: tableMainRef }, { default: content })
          : h('div', { ref: tableMainRef }, [content()]);
      }
    });
    const wrapper = mount(View);
    try {
      await nextTick(); await vi.runAllTimersAsync(); await nextTick();
      expect(wrapper.get('input').attributes('aria-label')).toBe('每页条数');
    } finally { wrapper.unmount(); i18n.setLocale(prior); }
  });
});

describe('CRUD 表格组件引用', () => {
  it('labels pagination through an Element Plus card component ref', async () => {
    const i18n = useAdminI18n(); const prior = i18n.locale.value;
    i18n.setLocale('en-US');
    const fixture = defineComponent({
      setup() {
        const { tableMainRef } = useArtCrudTableLayout();
        return () => h(ElCard, { ref: tableMainRef }, () =>
          h('div', { class: 'el-pagination' }, h('input', { class: 'el-select__input' })));
      }
    });
    const wrapper = mount(fixture);
    try {
      await flushPromises();
      expect(wrapper.get('input').attributes('aria-label')).toBe('Page size');
    } finally { wrapper.unmount(); i18n.setLocale(prior); }
  });
});
