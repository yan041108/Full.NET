import { execFileSync } from 'node:child_process';
import { copyFile, cp, mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const chart = fileURLToPath(new URL('../../deploy/helm/fullnet/', import.meta.url));
const windowTemplate = new URL('../../deploy/messaging/cdc-cutover-pod.tpl', import.meta.url);
const [release, namespace, ...files] = process.argv.slice(2);
const dnsLabel = /^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$/u;
if (!release || !namespace || !dnsLabel.test(release) || !dnsLabel.test(namespace) || !files.length) {
  throw new Error('用法：node eng/deploy/Render-FullNetCdcWindow.mjs <API Release> <命名空间> <values 文件> [...]');
}

// 只在临时 Chart 中加入单次 Pod。正式发布和 Helm 回滚均不持有这个资源或开启参数。
const directory = await mkdtemp(path.join(tmpdir(), 'fullnet-cdc-window-'));
try {
  for (const name of ['Chart.yaml', 'values.yaml', 'values.schema.json']) {
    await copyFile(path.join(chart, name), path.join(directory, name));
  }
  await cp(path.join(chart, 'templates'), path.join(directory, 'templates'), { recursive: true });
  const template = 'templates/cdc-cutover-pod.yaml';
  await copyFile(windowTemplate, path.join(directory, template));
  // 文件路径限定为本地路径，不接受任意 Helm 参数。仅输出草案，不读取集群和 Secret。
  const rendered = execFileSync(process.env.FULLNET_HELM_BINARY ?? 'helm', [
    'template', release, directory, '--namespace', namespace, '--show-only', template,
    ...files.flatMap(file => ['--values', path.resolve(file)]),
  ], { encoding: 'utf8', windowsHide: true, stdio: ['ignore', 'pipe', 'inherit'] });
  const pod = JSON.parse(rendered.replace(/^---\r?\n# Source: [^\n]+\n/u, ''));
  if (pod.kind !== 'Pod' || pod.metadata.namespace !== namespace) throw new Error('未生成单个目标命名空间的切流 Pod。');
  process.stdout.write(JSON.stringify(pod, null, 2) + '\n');
} finally {
  await rm(directory, { recursive: true, force: true });
}
