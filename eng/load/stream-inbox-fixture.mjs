import { once } from 'node:events';
import { inboxFixtureBatches } from './table-scale.mjs';

// 仅把夹具写给本地测试进程。首档以外的扩容必须另过逐卷容量预检。
const [level, distribution = 'hot', ...extra] = process.argv.slice(2);
if (!['smoke', 'S'].includes(level) || !['hot', 'uniform'].includes(distribution) || extra.length)
  throw new Error('仅接受 smoke 或 S 档，分布必须为 hot 或 uniform。');
const rows = level === 'S' ? 100_000 : 1000;
for (const { batch, nextOffset } of inboxFixtureBatches({ rows: 100_000, batchSize: 100, distribution })) {
  if (!process.stdout.write(JSON.stringify(batch) + '\n')) await once(process.stdout, 'drain');
  if (nextOffset === rows) break;
}
