import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const inheritedEnv = Object.fromEntries(
  Object.entries(process.env).filter(([key, value]) => value !== undefined && !key.startsWith('='))
);
const env = {
  ...inheritedEnv,
  FULLNET_E2E_AUTH_REFRESH_PROBE: '1',
  FULLNET_E2E_SKIP_OIDC_FIXTURES: '1',
  Identity__AccessTokenMinutes: process.env.Identity__AccessTokenMinutes ?? '2'
};

const child = spawn(
  process.execPath,
  [
    fileURLToPath(new URL('../node_modules/@playwright/test/cli.js', import.meta.url)),
    'test',
    'tests/notifications-auth-refresh.spec.mjs',
    ...process.argv.slice(2)
  ],
  {
    cwd: fileURLToPath(new URL('..', import.meta.url)),
    env,
    stdio: 'inherit',
    windowsHide: true
  }
);

const code = await new Promise((resolve, reject) => {
  child.once('error', reject);
  child.once('exit', resolve);
});

process.exitCode = code ?? 1;
