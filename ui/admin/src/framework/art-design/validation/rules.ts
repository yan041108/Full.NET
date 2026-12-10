import type { FormItemRule } from 'element-plus';

/** 必填规则：字符串按 trim 后判空，数字/布尔/数组按常规空值判断。 */
export function requiredRule(message: string): FormItemRule {
  return {
    validator: (_rule, value, callback) => {
      const empty = value === undefined
        || value === null
        || (typeof value === 'string' && value.trim() === '')
        || (typeof value === 'number' && Number.isNaN(value))
        || (Array.isArray(value) && value.length === 0);
      if (empty) {
        callback(new Error(message));
        return;
      }
      callback();
    },
    trigger: ['blur', 'change']
  };
}

/** 最大长度规则：只作用于字符串，空值交给必填规则处理。 */
export function maxLengthRule(max: number, message: string): FormItemRule {
  return {
    validator: (_rule, value, callback) => {
      const text = typeof value === 'string' ? value.trim() : '';
      if (text.length > max) {
        callback(new Error(message));
        return;
      }
      callback();
    },
    trigger: ['blur', 'change']
  };
}

/** 正则格式规则：空值交给必填规则处理，避免一次提交出现两条错误。 */
export function patternRule(pattern: RegExp, message: string): FormItemRule {
  return {
    validator: (_rule, value, callback) => {
      if (value === undefined || value === null || value === '') {
        callback();
        return;
      }
      const text = String(value).trim();
      if (text !== '' && !pattern.test(text)) {
        callback(new Error(message));
        return;
      }
      callback();
    },
    trigger: ['blur', 'change']
  };
}

/** http/https 绝对地址规则：拒绝空值以外的相对地址、其他协议和带凭据地址。 */
export function httpUrlRule(message: string): FormItemRule {
  return {
    validator: (_rule, value, callback) => {
      const text = typeof value === 'string' ? value.trim() : '';
      if (text === '') {
        callback();
        return;
      }
      try {
        const url = new URL(text);
        if ((url.protocol === 'http:' || url.protocol === 'https:')
            && url.host.length > 0
            && !url.username
            && !url.password) {
          callback();
          return;
        }
      } catch {
        // 交给统一错误提示。
      }
      callback(new Error(message));
    },
    trigger: ['blur', 'change']
  };
}

/** 绝对地址规则：允许任意协议，仅要求绝对 URI；空值交给必填规则。 */
export function absoluteUrlRule(message: string): FormItemRule {
  return {
    validator: (_rule, value, callback) => {
      const text = typeof value === 'string' ? value.trim() : '';
      if (text === '') {
        callback();
        return;
      }
      try {
        if (new URL(text).protocol !== '') {
          callback();
          return;
        }
      } catch {
        // 交给统一错误提示。
      }
      callback(new Error(message));
    },
    trigger: ['blur', 'change']
  };
}

/** 整数范围规则：空值交给必填规则处理。 */
export function integerRangeRule(min: number, max: number, message: string): FormItemRule {
  return {
    validator: (_rule, value, callback) => {
      if (value === undefined || value === null || value === '') {
        callback();
        return;
      }
      if (typeof value !== 'number' || !Number.isInteger(value) || value < min || value > max) {
        callback(new Error(message));
        return;
      }
      callback();
    },
    trigger: ['blur', 'change']
  };
}

/** JSON 对象规则：空值交给必填规则处理，数组和基础类型都不算对象。 */
export function jsonObjectRule(message: string): FormItemRule {
  return {
    validator: (_rule, value, callback) => {
      const text = typeof value === 'string' ? value.trim() : '';
      if (text === '') {
        callback();
        return;
      }
      try {
        const parsed: unknown = JSON.parse(text);
        if (parsed !== null && typeof parsed === 'object' && !Array.isArray(parsed)) {
          callback();
          return;
        }
      } catch {
        // 交给统一错误提示。
      }
      callback(new Error(message));
    },
    trigger: ['blur', 'change']
  };
}
