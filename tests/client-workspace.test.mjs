import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';

const [
  workspace,
  rootPackage,
  tokens,
  notices,
  localeCatalog,
  glossary,
  uniappPackage,
  uniappE2ePackage,
  flutterPackage,
  clientCi
] = await Promise.all([
  readFile('pnpm-workspace.yaml', 'utf8'),
  readFile('package.json', 'utf8'),
  readFile('packages/design-tokens/src/tokens.css', 'utf8'),
  readFile('THIRD-PARTY-NOTICES', 'utf8'),
  readFile('localization/locales.json', 'utf8'),
  readFile('localization/glossary.json', 'utf8'),
  readFile('clients/uniapp/package.json', 'utf8'),
  readFile('tests/e2e/uniapp-h5/package.json', 'utf8'),
  readFile('clients/flutter/package.json', 'utf8'),
  readFile('.github/workflows/ci.yml', 'utf8')
]);

assert.match(workspace, /packages\/\*/);
assert.match(workspace, /ui\/\*/);
assert.match(workspace, /clients\/\*/);

const packageDefinition = JSON.parse(rootPackage);
assert.equal(packageDefinition.private, true);
assert.match(packageDefinition.packageManager, /^pnpm@10\./);
assert.equal(packageDefinition.engines.node, '>=24 <25');
assert.equal(packageDefinition.scripts['test:workspace'],
  'node --test tests/client-workspace.test.mjs tests/client-audit-policy.test.mjs tests/client-braces-security.test.mjs tests/client-toolchain-compatibility.test.mjs',
  '工作区入口必须在 CI 同时执行依赖审计策略和实际工具链安全回归');
assert.equal(
  packageDefinition.scripts['test:localization'],
  'node --test tests/localization-contract.test.mjs'
);
assert.equal(
  packageDefinition.scripts['test:clients'],
  'pnpm --recursive --filter=!@fullnet/admin-parity-e2e --filter=!@fullnet/admin-real-stack-e2e --filter=!@fullnet/uniapp-h5-e2e --filter=!@fullnet/admin-layui --if-present test'
);
assert.equal(
  packageDefinition.scripts['build:clients'],
  'pnpm --recursive --filter=!@fullnet/admin-layui --if-present build'
);
assert.equal(
  packageDefinition.scripts['test:e2e:admin'],
  'pnpm --filter @fullnet/admin-parity-e2e test'
);
assert.equal(
  packageDefinition.scripts['test:e2e:layui-frozen'],
  'pnpm --filter @fullnet/admin-parity-e2e test:layui-frozen'
);
assert.equal(
  packageDefinition.scripts['test:e2e'],
  'pnpm test:e2e:admin'
);
assert.equal(
  packageDefinition.scripts['test:e2e:uniapp'],
  'pnpm --filter @fullnet/uniapp-h5-e2e test'
);
assert.equal(
  packageDefinition.scripts['audit:clients'],
  'node scripts/audit-client-dependencies.mjs'
);
// DCloud 的 H5 构建从公共 hoist 解析编译器，因此根工作区必须钉住与 Vue I18n 同版的实现。
assert.equal(
  packageDefinition.pnpm.overrides['@intlify/message-compiler'],
  '11.4.22',
  'vue-i18n 与 DCloud 公共依赖提升必须统一使用已验证的消息编译器版本'
);
assert.deepEqual(packageDefinition.pnpm.overrides, {
  glob: '15.0.14',
  'parse5@>=7 <8.1.1': '8.1.1',
  '@isaacs/nonrecursive-glob-match@<1.1.11': '1.1.11',
  'semver@>=6 <6.3.2': '6.3.2',
  'semver@>=7 <7.8.6': '7.8.6',
  'minimatch@>=7 <11.0.25': '11.0.25',
  '@intlify/message-compiler': '11.4.22',
  '@dcloudio/uni-cli-shared>@intlify/core-base': '11.4.22',
  '@dcloudio/uni-cli-shared>@intlify/shared': '11.4.22',
  '@intlify/message-resolver@9.1.9': '9.1.11',
  '@intlify/message-resolver@9.1.10': '9.1.11',
  '@jimp/jpeg>jpeg-js': '0.4.4',
  '@dcloudio/uni-mp-weixin>ws': '8.23.4',
  'ws@>=7 <7.5.16': '7.5.16',
  'ws@>=8 <8.23.4': '8.23.4',
  'terser@>=5 <5.51.3': '5.51.3',
  'protobufjs@>=7 <7.6.6': '7.6.6',
  '@dcloudio/uni-cli-shared>adm-zip': '0.6.1',
  browserslist: '4.28.8',
  'source-map-js': '1.2.2',
  '@vue/server-renderer': '3.5.42',
  'vitest@3.2.6>tinypool': '2.1.2',
  nanoid: '3.3.18',
  undici: '7.30.1',
  'brace-expansion': '2.1.7',
  '@grpc/grpc-js': '1.14.6',
  braces: 'workspace:@fullnet/braces@0.1.0',
  vue: '3.5.42',
  'proxy-addr': '2.0.8',
  '@dcloudio/vite-plugin-uni>@vitejs/plugin-legacy': '6.1.1',
  '@dcloudio/vite-plugin-uni>@vitejs/plugin-vue-jsx': '4.2.0',
  '@dcloudio/uni-cli-shared>esbuild': '0.25.12',
  '@dcloudio/vite-plugin-uni>express': '4.22.3',
  'express@4.22.3>body-parser': '1.20.9',
  'axios@1.22.0>follow-redirects': '1.16.2',
  '@babel/core@7.25.2': '7.29.7',
  postcss: '8.5.23',
  'postcss-selector-parser': '7.1.8',
  qs: '6.16.1',
  'dockerode>uuid': '11.1.1',
  '@dcloudio/uni-mp-weixin>jimp': '1.6.1',
  'zod@^3': '4.6.7',
  'vite@8.1.5': '8.1.7',
  'vitest@4.1.11': '4.1.12'
});
assert.deepEqual(packageDefinition.pnpm.peerDependencyRules, {
  allowedVersions: {
    '@dcloudio/vite-plugin-uni>vite': '6.4.6',
    'vitest>vite': '6.4.6 || 8.1.7',
    '@vitest/mocker>vite': '6.4.6 || 8.1.7'
  }
});

const uniappDefinition = JSON.parse(uniappPackage);
assert.equal(uniappDefinition.name, '@fullnet/uniapp');
assert.equal(uniappDefinition.private, true);
assert.equal(uniappDefinition.type, 'module');
assert.equal(uniappDefinition.scripts.test, 'vitest run');
assert.equal(uniappDefinition.scripts.typecheck, 'vue-tsc --noEmit -p tsconfig.json');
assert.equal(uniappDefinition.scripts['build:h5'], 'uni build -p h5');
assert.equal(uniappDefinition.scripts['build:mp-weixin'], 'uni build -p mp-weixin');
assert.equal(uniappDefinition.scripts['build:mp-alipay'], 'uni build -p mp-alipay');
assert.equal(uniappDefinition.dependencies['vue-i18n'], '11.4.22');
assert.equal(uniappDefinition.devDependencies.vite, '6.4.6');
assert.equal(uniappDefinition.devDependencies.vitest, '4.1.11');
// 小程序内置 CSS 插件按 sass 名称加载，与 H5 共用同版 Embedded 实现。
assert.equal(uniappDefinition.devDependencies.sass, 'npm:sass-embedded@1.100.0');

const uniappE2eDefinition = JSON.parse(uniappE2ePackage);
assert.equal(uniappE2eDefinition.name, '@fullnet/uniapp-h5-e2e');
assert.equal(uniappE2eDefinition.private, true);
assert.equal(uniappE2eDefinition.type, 'module');
assert.equal(uniappE2eDefinition.scripts.test, 'playwright test');
assert.equal(
  uniappE2eDefinition.scripts.pretest,
  'pnpm --filter @fullnet/uniapp build:h5',
  'H5 E2E 必须先重建生产产物，避免 DEV bridge 扫描误用陈旧构建'
);
assert.equal(uniappE2eDefinition.devDependencies['@playwright/test'], '1.61.1');

const flutterDefinition = JSON.parse(flutterPackage);
assert.equal(flutterDefinition.name, '@fullnet/flutter-client');
assert.equal(flutterDefinition.private, true);
assert.equal(flutterDefinition.scripts.test, 'node --test test/contract.test.mjs');

for (const command of [
  'pnpm --filter @fullnet/uniapp test',
  'pnpm --filter @fullnet/uniapp typecheck',
  'pnpm --filter @fullnet/uniapp build:h5',
  'pnpm --filter @fullnet/uniapp build:mp-weixin',
  'pnpm --filter @fullnet/uniapp build:mp-alipay',
  'pnpm --filter @fullnet/flutter-client test',
  'pnpm test:e2e:uniapp'
]) {
  assert.match(clientCi, new RegExp(command.replaceAll(/[.*+?^${}()|[\]\\]/g, '\\$&')));
}
assert.match(clientCi, /tests\/e2e\/uniapp-h5\/playwright-report/);
assert.match(clientCi, /pnpm audit:clients/);
assert.doesNotMatch(clientCi, /@fullnet\/admin-layui/);
assert.match(clientCi, /pnpm test:e2e:admin/);
assert.doesNotMatch(clientCi, /admin-layui exec vite/);
assert.match(clientCi, /pnpm test:governance/);

const catalog = JSON.parse(localeCatalog);
assert.equal(catalog.defaultLocale, 'zh-CN');
assert.deepEqual(
  catalog.supportedLocales.map(locale => locale.tag),
  ['zh-CN', 'en-US']
);
assert.ok(
  catalog.supportedLocales.every(locale =>
    ['dotnet', 'web', 'uniapp', 'flutter'].every(
      platform => locale.platformMappings[platform]
    )
  )
);

const glossaryDefinition = JSON.parse(glossary);
assert.ok(Array.isArray(glossaryDefinition.terms));
assert.ok(glossaryDefinition.terms.length > 0);

assert.match(tokens, /--fullnet-color-accent:/);
assert.match(tokens, /--fullnet-shell-sidebar-width:/);
assert.match(tokens, /--fullnet-font-sans:/);

assert.match(notices, /Layui/i);
assert.match(notices, /MIT/i);
assert.match(notices, /uni-app\/DCloud/i);
assert.match(notices, /Apache-2\.0/i);
assert.match(notices, /Vue I18n/i);
assert.match(notices, /Confluent\.Kafka/i);
