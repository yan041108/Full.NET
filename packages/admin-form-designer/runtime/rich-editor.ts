import { Editor } from '@tiptap/core';
import StarterKit from '@tiptap/starter-kit';
import DOMPurify from 'dompurify';
import { defineComponent, h, onBeforeUnmount, onMounted, ref, watch, type PropType } from 'vue';

// VForm 原始设计资产独立保存。只有编辑器的输入、剪贴板及变更回传经过格式白名单。
export function sanitizeRichText(value: string): string {
  return DOMPurify.sanitize(value, {
    ALLOWED_TAGS: ['p', 'br', 'strong', 'b', 'em', 'i', 'u', 's', 'strike', 'a', 'blockquote',
      'ol', 'ul', 'li', 'h1', 'h2', 'h3', 'h4', 'h5', 'h6', 'pre', 'code', 'hr'],
    ALLOWED_ATTR: ['href', 'start'],
    ALLOW_DATA_ATTR: false,
    ALLOW_ARIA_ATTR: false,
    ALLOWED_URI_REGEXP: /^(?:https?:\/\/|mailto:|\d+$)/i
  });
}

// 上游控件通过 vue3-quill 别名消费该组件，只交换 HTML 和焦点事件。
export const quillEditor = defineComponent({
  name: 'FullNetRichTextEditor',
  props: {
    value: String,
    options: Object as PropType<{ placeholder?: string }>,
    disabled: Boolean
  },
  emits: ['update:value', 'change', 'focus', 'blur'],
  setup(props, { emit }) {
    const element = ref<HTMLElement>();
    let editor: Editor | undefined;
    const english = document.documentElement.lang.startsWith('en');
    const tools = [
      { label: english ? 'Bold' : '加粗', run: (e: Editor) => e.chain().focus().toggleBold().run() },
      { label: english ? 'Italic' : '斜体', run: (e: Editor) => e.chain().focus().toggleItalic().run() },
      { label: english ? 'Underline' : '下划线', run: (e: Editor) => e.chain().focus().toggleUnderline().run() },
      { label: english ? 'Heading' : '标题', run: (e: Editor) => e.chain().focus().toggleHeading({ level: 2 }).run() },
      { label: english ? 'Bullet list' : '项目列表', run: (e: Editor) => e.chain().focus().toggleBulletList().run() },
      { label: english ? 'Ordered list' : '编号列表', run: (e: Editor) => e.chain().focus().toggleOrderedList().run() },
      { label: english ? 'Clear format' : '清除格式', run: (e: Editor) => e.chain().focus().unsetAllMarks().clearNodes().run() }
    ];

    function publish(current: Editor) {
      const html = current.isEmpty ? '' : sanitizeRichText(current.getHTML());
      emit('update:value', html);
      emit('change', { html, text: current.getText() });
    }

    function syncValue(value = '') {
      if (!editor) return;
      const safe = sanitizeRichText(value);
      // 父组件回显不得重置光标或触发二次变更。
      if (safe !== sanitizeRichText(editor.getHTML())) {
        editor.commands.setContent(safe, { emitUpdate: false });
      }
      if (value !== safe) publish(editor);
    }

    onMounted(() => {
      editor = new Editor({
        element: element.value,
        editable: !props.disabled,
        extensions: [StarterKit.configure({
          trailingNode: false,
          link: { openOnClick: false, autolink: false, linkOnPaste: false }
        })],
        editorProps: {
          transformPastedHTML: sanitizeRichText,
          attributes: { role: 'textbox', 'aria-multiline': 'true',
            'aria-label': props.options?.placeholder || (english ? 'Rich text' : '富文本') }
        },
        onUpdate: ({ editor }) => publish(editor),
        onFocus: () => emit('focus'),
        onBlur: () => emit('blur')
      });
      syncValue(props.value);
    });
    watch(() => props.value, syncValue);
    watch(() => props.disabled, disabled => editor?.setEditable(!disabled, false));
    onBeforeUnmount(() => editor?.destroy());

    return () => h('div', { class: 'fn-rich-editor' }, [
      h('div', { class: 'fn-rich-tools' }, tools.map(tool => h('button', {
        type: 'button', disabled: props.disabled,
        onMousedown: (event: MouseEvent) => event.preventDefault(),
        onClick: () => { if (editor && !props.disabled) tool.run(editor); }
      }, tool.label))),
      h('div', { ref: element, 'data-placeholder': props.options?.placeholder })
    ]);
  }
});
