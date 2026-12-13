import { defineConfig } from '@playwright/test';

const legacyPort = Number(process.env.FULLNET_PARITY_LEGACY_PORT ?? 15173);
const bffPort = Number(process.env.FULLNET_PARITY_BFF_PORT ?? 15178);
if (legacyPort === bffPort || [legacyPort, bffPort].some(port => !Number.isInteger(port) || port < 1 || port > 65535)) {
  throw new Error('两种认证模式需要不同的有效端口。');
}

// 认证模式在 Vite 启动时确定。两类邀请旅程各用独立端口，避免同一页面混用两种会话协议。
function adminServer(port, mode) {
  return {
    command: `pnpm --dir ../../.. --filter @fullnet/admin exec vite --host 127.0.0.1 --port ${port} --logLevel error`,
    url: `http://127.0.0.1:${port}`,
    env: { VITE_REALTIME_ENABLED: 'false', VITE_IDENTITY_AUTH_MODE: mode },
    reuseExistingServer: !process.env.CI,
    stdout: process.env.PLAYWRIGHT_WEBSERVER_LOGS === '1' ? 'pipe' : 'ignore',
    stderr: 'pipe'
  };
}

export default defineConfig({
  testDir: './tests',
  fullyParallel: true,
  // 完整并发套件包含 Element Plus 页面与 axe 扫描，CI 冷启动时 30 秒不足以覆盖单用例生命周期。
  timeout: 60_000,
  expect: {
    timeout: 10_000
  },
  // Element Plus 与浏览器可访问性扫描内存占用较高，限制并发可避免 Vite/Edge 被系统回收。
  workers: 4,
  forbidOnly: Boolean(process.env.GITHUB_ACTIONS),
  retries: process.env.GITHUB_ACTIONS ? 1 : 0,
  reporter: process.env.GITHUB_ACTIONS ? 'github' : 'line',
  use: {
    // 本地复用系统 Edge，GitHub Actions 则使用流水线安装的 Chromium。
    channel: process.env.GITHUB_ACTIONS ? undefined : 'msedge',
    trace: 'retain-on-failure'
  },
  webServer: [adminServer(legacyPort, 'legacy'), adminServer(bffPort, 'oidc-center')],
  projects: [
    {
      name: 'vue-admin',
      metadata: { clientKind: 'vue' },
      use: { baseURL: `http://127.0.0.1:${legacyPort}` }
    }
  ]
});
