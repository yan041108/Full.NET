import base from './playwright.bff.config.mjs';

export default {
  ...base,
  testMatch: 'jobs-batch.spec.mjs',
  timeout: 120_000,
  use: { ...base.use, screenshot: 'off' }
};
