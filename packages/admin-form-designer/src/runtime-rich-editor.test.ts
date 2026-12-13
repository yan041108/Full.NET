import { mount } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';
import { quillEditor, sanitizeRichText } from '../runtime/rich-editor';

const payloads = [
  '<img src="x" onerror="alert(1)">',
  '<a href="javascript:alert(1)">link</a>',
  '<svg onload="alert(1)"></svg>',
  '<p onclick="alert(1)">text</p>',
  '<iframe src="javascript:alert(1)"></iframe>'
];
const dangerous = /onerror|onload|onclick|javascript:|<iframe|<svg/i;

describe('表单富文本边界', () => {
  it.each(payloads)('清理导入和剪贴板：%s', payload => {
    expect(sanitizeRichText(payload)).not.toMatch(dangerous);
  });

  it.each(payloads)('编辑区域和回传仅保留允许的格式：%s', payload => {
    const wrapper = mount(quillEditor, { props: { value: '<p><strong>正文</strong></p>' + payload } });
    expect(wrapper.get('.tiptap').html()).not.toMatch(dangerous);
    const html = wrapper.emitted('update:value')?.[0]?.[0];
    expect(html).toContain('<strong>正文</strong>');
    expect(html).not.toMatch(dangerous);
    expect(wrapper.emitted('change')?.[0]?.[0]).toMatchObject({ html });
    wrapper.unmount();
  });

  it('同步只读、恢复编辑和外部值，不重复回写', async () => {
    const wrapper = mount(quillEditor, { props: { value: '<p>正文</p>', disabled: true } });
    expect(wrapper.get('.tiptap').attributes('contenteditable')).toBe('false');
    expect(wrapper.get('button').attributes('disabled')).toBeDefined();
    await wrapper.setProps({ disabled: false, value: '<p>新内容</p>' });
    expect(wrapper.get('.tiptap').attributes('contenteditable')).toBe('true');
    expect(wrapper.get('.tiptap').text()).toBe('新内容');
    expect(wrapper.emitted('change')).toBeUndefined();
    await wrapper.findAll('button')[3]!.trigger('click');
    expect(wrapper.emitted('update:value')?.at(-1)?.[0]).toBe('<h2>新内容</h2>');
    wrapper.unmount();
  });
});
