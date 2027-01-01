import base from './playwright.bff.config.mjs';

export default {
  ...base,
  testMatch: 'jobs-http-cron.spec.mjs',
  timeout: 100_000,
  projects: base.projects.filter(project => project.name === 'desktop'),
  use: { ...base.use, screenshot: 'off', actionTimeout: 12_000 }
};
