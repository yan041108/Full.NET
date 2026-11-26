import { mount } from '@vue/test-utils';
import { describe, expect, it, vi } from 'vitest';
import { nextTick } from 'vue';
import DOMPurify from 'dompurify';
import { Quill, quillEditor } from '../runtime/quill.js';

// GHSA-v3m3-f69x-jf25 缓解回归：验证 runtime/quill.js 在导入、text-change 回传与
// getSemanticHTML 导出三个 HTML 边界对危险载荷都输出 DOMPurify 清理后的内容。
// 这是缓解有效性的回归测试，不断言复现上游漏洞本身；上游 quill 2.0.3 仍无修复版本。
const payloads = [
  '<img src="x" onerror="alert(1)">',
  '<a href="javascript:alert(1)">link</a>',
  '<svg onload="alert(1)"></svg>',
  '<p onclick="alert(1)">text</p>',
  '<iframe src="javascript:alert(1)"></iframe>'
];
const dangerous = /onerror|onload|onclick|javascript:|<iframe|<svg/i;

function createEditor(value: string) {
  const element = document.createElement('div');
  document.body.append(element);
  const editor = new Quill(element, { theme: 'snow' });
  editor.clipboard.dangerouslyPasteHTML(value, 'silent');
  return editor;
}

describe('runtime/quill.js HTML 边界清理', () => {
  it.each(payloads)('getSemanticHTML 导出清理：%s', payload => {
    const editor = createEditor(payload);
    expect(editor.getSemanticHTML()).not.toMatch(dangerous);
  });

  it.each(payloads)('组件导入与 text-change 回传清理：%s', async payload => {
    const wrapper = mount(quillEditor, { props: { value: payload }, attachTo: document.body });
    await nextTick();
    for (const call of wrapper.emitted('update:value') ?? []) {
      expect(String(call[0])).not.toMatch(dangerous);
    }
    for (const call of wrapper.emitted('change') ?? []) {
      expect(String((call[0] as { html: string }).html)).not.toMatch(dangerous);
    }
    wrapper.unmount();
  });

  it('getSemanticHTML 导出确实调用 DOMPurify.sanitize 包裹原始输出', () => {
    const spy = vi.spyOn(DOMPurify, 'sanitize');
    try {
      const editor = createEditor('<p>hello</p>');
      spy.mockClear();
      editor.getSemanticHTML();
      expect(spy).toHaveBeenCalled();
    } finally {
      spy.mockRestore();
    }
  });
});
