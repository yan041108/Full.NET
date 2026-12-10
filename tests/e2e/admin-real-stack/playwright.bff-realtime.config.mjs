import base from './playwright.bff.config.mjs';

export default {
  ...base,
  testMatch: 'realtime-auth-refresh.spec.mjs',
  timeout: 130_000,
  use: { ...base.use, screenshot: 'off' }
};
