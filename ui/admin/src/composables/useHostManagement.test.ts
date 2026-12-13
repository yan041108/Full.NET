import { defineComponent, h } from 'vue';
import { describe, expect, it, vi } from 'vitest';
import { mount, flushPromises } from '@vue/test-utils';
import { createOutputSession, deferred } from '../test/data-output-fixtures';
import { useHostManagement } from './useHostManagement';

describe.each(['settings.config', 'jobs.schedules'])('%s 管理页', prefix => {
  function setup() {
    const permission = prefix + '.delete';
    const { pinia, session } = createOutputSession([prefix + '.read', permission]);
    Object.assign(session.currentUser!, { scope: 'host', actorScope: 'host', tenantId: null });
    const write = vi.fn(async (_signal: AbortSignal) => 'ok');
    const reload = vi.fn(async () => {});
    const failed = vi.fn();
    let state!: ReturnType<typeof useHostManagement>;
    const wrapper = mount(defineComponent({
      setup() {
        state = useHostManagement(prefix + '.read', vi.fn(), reload, failed);
        return () => h('div');
      }
    }), { global: { plugins: [pinia] } });
    const confirm = () => state.change({ permission, write, confirm: { title: '删除', message: '删除记录' } });
    return { state, session, write, reload, failed, wrapper, confirm };
  }

  it('目录刷新使原确认失效，强制改密时禁止再次确认', async () => {
    const { state, session, write, wrapper, confirm } = setup();
    confirm();
    expect(state.confirmation.value).toBeDefined();
    state.beginList()?.finish();
    state.confirmChange();
    confirm();
    session.currentUser!.passwordChangeRequired = true;
    state.confirmChange(); confirm();
    await flushPromises();
    expect(state.canRead.value).toBe(false);
    expect(state.confirmation.value).toBeUndefined();
    expect(write).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it('强制改密期间不接收迟到的写入结果，恢复后只读回一次', async () => {
    const { state, session, write, wrapper, confirm, failed, reload } = setup();
    const pending = deferred<string>();
    write.mockReturnValueOnce(pending.promise);
    confirm(); state.confirmChange();
    session.currentUser!.passwordChangeRequired = true;
    expect(write.mock.calls[0]![0].aborted).toBe(true);
    session.switching = true;
    session.currentUser!.passwordChangeRequired = false;
    expect(state.begin()).toBeUndefined();
    session.switching = false;
    pending.reject({ status: 409, code: 'conflict' });
    await flushPromises();
    expect(write).toHaveBeenCalledOnce();
    expect(failed).not.toHaveBeenCalled();
    expect(reload).toHaveBeenCalledTimes(2);
    wrapper.unmount();
  });
});
