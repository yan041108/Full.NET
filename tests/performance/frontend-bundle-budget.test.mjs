import assert from 'node:assert/strict';
import { mkdtemp, mkdir, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import path from 'node:path';
import test from 'node:test';
import * as bundleBudget
  from '../../scripts/testing/check-frontend-bundle-budget.mjs';

const {
  evaluateBudget,
  measureStaticJavaScriptGraph
} = bundleBudget;

test('静态依赖图计入同步 import 并排除动态 import', async () => {
  const root = await mkdtemp(path.join(tmpdir(), 'fullnet-bundle-budget-'));
  try {
    const assets = path.join(root, 'assets');
    await mkdir(assets);
    await writeFile(
      path.join(assets, 'index-entry.js'),
      'import "./shared.js"; const load = () => import("./lazy.js");'
    );
    await writeFile(
      path.join(assets, 'shared.js'),
      'import "./nested.js"; export const shared = true;'
    );
    await writeFile(path.join(assets, 'nested.js'), 'export const nested = true;');
    await writeFile(path.join(assets, 'lazy.js'), 'export const lazy = true;');

    const result = await measureStaticJavaScriptGraph(root, {
      directory: 'assets',
      entryPrefix: 'index-',
      entrySuffix: '.js',
      followStaticImports: true
    });

    assert.deepEqual(
      result.files.map(file => path.basename(file)).sort(),
      ['index-entry.js', 'nested.js', 'shared.js']
    );
  } finally {
    await rm(root, { recursive: true, force: true });
  }
});

test('预算只允许配置比例内的相对退化', () => {
  assert.doesNotThrow(() => evaluateBudget(
    'Vue initial JS',
    { minifiedBytes: 1049, gzipBytes: 524, brotliBytes: 420 },
    {
      minifiedBytes: 1000,
      gzipBytes: 500,
      brotliBytes: 400,
      maxRegressionPercent: 5
    }
  ));

  assert.throws(
    () => evaluateBudget(
      'Vue initial JS',
      { minifiedBytes: 1051, gzipBytes: 500, brotliBytes: 400 },
      {
        minifiedBytes: 1000,
        gzipBytes: 500,
        brotliBytes: 400,
        maxRegressionPercent: 5
      }
    ),
    /Vue initial JS.*minified/
  );
});

test('登录后概览预算合并入口与按需资产的静态依赖且共享文件只计一次', async () => {
  const root = await mkdtemp(path.join(tmpdir(), 'fullnet-authenticated-bundle-'));
  try {
    const assets = path.join(root, 'assets'); await mkdir(assets);
    await writeFile(path.join(assets, 'index-entry.js'), 'import "./shared.js"; const overview = () => import("./OverviewView-page.js");');
    await writeFile(path.join(assets, 'shared.js'), 'export const shared = true;');
    await writeFile(path.join(assets, 'OverviewView-page.js'), 'import "./shared.js"; import "./metrics.js";');
    await writeFile(path.join(assets, 'ArtAdminShell-shell.js'), 'import "./shared.js";');
    await writeFile(path.join(assets, 'metrics.js'), 'export const metric = true;');
    const definition = { directory: 'assets', entryPrefix: 'index-', entrySuffix: '.js', followStaticImports: true,
      additionalEntryPrefixes: ['OverviewView-', 'ArtAdminShell-'] };
    const result = await measureStaticJavaScriptGraph(root, definition);
    assert.deepEqual(result.files.map(file => path.basename(file)).sort(), ['ArtAdminShell-shell.js', 'OverviewView-page.js', 'index-entry.js', 'metrics.js', 'shared.js']);
    await assert.rejects(measureStaticJavaScriptGraph(root, { ...definition, additionalEntryPrefixes: ['MissingView-'] }), /found 0/);
  } finally { await rm(root, { recursive: true, force: true }); }
});

test('延迟加载资产可以按稳定前缀纳入独立预算', async () => {
  const root = await mkdtemp(path.join(tmpdir(), 'fullnet-lazy-budget-'));
  try {
    const assets = path.join(root, 'assets');
    await mkdir(assets);
    await writeFile(path.join(assets, 'FullNetChart-hash.js'), 'export const chart = true;');
    await writeFile(path.join(assets, 'index-entry.js'), 'export const entry = true;');

    const result = await bundleBudget.measureJavaScriptAsset(root, {
      directory: 'assets',
      assetPrefix: 'FullNetChart-',
      assetSuffix: '.js'
    });

    assert.deepEqual(
      result.files.map(file => path.basename(file)),
      ['FullNetChart-hash.js']
    );
    assert.equal(result.minifiedBytes, 26);
    assert.ok(result.gzipBytes > 0);
    assert.ok(result.brotliBytes > 0);
  } finally {
    await rm(root, { recursive: true, force: true });
  }
});

test('Brotli 预算独立阻止越界，遗漏基线或统计值也无法通过', () => {
  const baseline = { minifiedBytes: 1000, gzipBytes: 500, brotliBytes: 400, maxRegressionPercent: 5 };
  for (const value of [undefined, 421, Number.NaN, -1]) {
    assert.throws(() => evaluateBudget('entry', { ...baseline, brotliBytes: value }, baseline), /brotli/);
  }
  assert.throws(() => evaluateBudget('entry', baseline, { ...baseline, brotliBytes: undefined }), /brotli/);
});
