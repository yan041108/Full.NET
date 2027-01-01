import type { Plugin } from 'vite';
import { messages, messageKeys } from '../../packages/admin-i18n/src/messages';

/** 按同一份键顺序输出各语言，避免每个语言包重复发送数千个完整业务键。 */
export function compactMessagesSource(): string {
  const columns = Object.entries(messages).map(([locale, dictionary]) => {
    const values = messageKeys.map(key => dictionary[key]);
    if (values.some(value => typeof value !== 'string') || Object.keys(dictionary).length !== messageKeys.length) {
      throw new Error(`Incomplete admin translation for ${locale}`);
    }
    return [locale, values];
  });
  return `export const messageKeys = Object.freeze(${JSON.stringify(messageKeys)});
export const messages = Object.create(null);
for (const [locale, values] of ${JSON.stringify(columns)}) {
  const dictionary = messages[locale] = Object.create(null);
  for (let i = 0; i < messageKeys.length; ++i) dictionary[messageKeys[i]] = values[i];
}
export const zhCN = messages['zh-CN'];`;
}

/** 仅压缩正式构建的静态字典。开发、类型检查沿用可读词条，格式化和语言选择共用原实现。 */
export function compactMessagesPlugin(): Plugin {
  return {
    name: 'fullnet-admin-messages',
    apply: 'build',
    enforce: 'pre',
    load(id) {
      if (id.replaceAll('\\', '/').endsWith('/packages/admin-i18n/src/messages.ts')) {
        return compactMessagesSource();
      }
    }
  };
}
