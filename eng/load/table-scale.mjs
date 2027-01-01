// 合成数据固定分布，既不读取业务数据，也不接受真实账号或数据库连接。
export const rowLevels = Object.freeze([100_000, 1_000_000, 10_000_000, 100_000_000]);
const startMs = Date.UTC(2026, 0, 1);
const ensure = (condition, message) => {
  if (!condition) throw new Error(message);
};

function integer(value, min = 1) {
  ensure(Number.isSafeInteger(value) && value >= min, '无效行数、容量或批量。');
  return value;
}

// 每次只批准一个相邻档。按每个卷的可用字节分别检查，不能用宿主空闲量代替数据库卷的实际可用量。
export function planTableScale({ provider, target, sample, volumes, allocation, candidate }) {
  ensure(['SqlServer', 'MySql', 'PostgreSql', 'Oracle'].includes(provider), '未登记数据库。');
  ensure(typeof candidate === 'string' && /^[a-f0-9]{64}$/.test(candidate), '缺少候选摘要。');
  const level = rowLevels.indexOf(target);
  ensure(level > 0 && sample?.rows === rowLevels[level - 1] &&
    sample.candidate === candidate && sample.provider === provider && sample.completed === true &&
    sample.correct === true && sample.budgetPassed === true, '缺少同一候选、同一数据库的上一档通过记录。');
  const needed = new Map();
  for (const resource of ['table', 'indexes', 'log', 'staging', 'backup']) {
    const name = allocation?.[resource];
    ensure(typeof name === 'string' && /^[a-z][a-z0-9-]*$/.test(name) && Object.hasOwn(volumes, name),
      '资源未绑定到实际容量卷。');
    // 独立新一轮装载，按整档预留，不假定上一轮已经清理或压缩率会提高。
    const bytes = integer(integer(sample.bytes?.[resource]) * (target / sample.rows));
    needed.set(name, integer((needed.get(name) ?? 0) + bytes));
  }
  const requirements = [];
  for (const [name, bytes] of needed) {
    const capacity = volumes[name];
    const usable = integer(capacity.freeBytes) - integer(capacity.recoveryReserveBytes);
    ensure(integer(bytes + integer(capacity.growthReserveBytes)) <= usable, '磁盘或恢复余量不足：' + name);
    requirements.push({ name, bytes, usable });
  }
  return { target, provider, candidate, requirements, status: 'PreflightOnly',
    capacity: 'Capacity-not-verified', rowsLoaded: 0 };
}

// 仅供隔离夹具。毫秒时间段和稳定序号组合成 UUID v7，保留大量时间相同的跨页记录。
function fixtureId(ms, index) {
  const time = ms.toString(16).padStart(12, '0');
  return time.slice(0, 8) + '-' + time.slice(8) + '-7000-8000-' + index.toString(16).padStart(12, '0');
}

export function* inboxFixtureBatches({ rows, batchSize, distribution, after = 0 }) {
  ensure(rowLevels.includes(rows) && integer(batchSize) <= 1000 && integer(after, 0) <= rows,
    '目标档位、批量或断点不合法。');
  ensure(['uniform', 'hot'].includes(distribution), '未知数据分布。');
  for (let start = after; start < rows; start += batchSize) {
    const end = Math.min(start + batchSize, rows);
    const batch = [];
    for (let i = start; i < end; i++) {
      const hot = distribution === 'hot' && i % 10 < 8;
      const tenant = hot ? 0 : distribution === 'uniform' ? i % 100 : 1 + (Math.floor(i / 10) * 2 + i % 2) % 99;
      const recipient = hot ? 0 : Math.floor(i / 100) % 32;
      const created = startMs + Math.floor(i / 256) * 1000;
      batch.push({
        id: fixtureId(created, i + 1), tenantId: fixtureId(startMs - 2000, tenant + 1),
        recipientUserId: fixtureId(startMs - 1000, tenant * 32 + recipient + 1),
        createdAtUtc: new Date(created).toISOString(), status: i % 3 ? 'unread' : 'read',
        title: '批次回执 ' + (i % 1024), content: '本地合成数据 ' + 'x'.repeat(32 + (i % 256)),
      });
    }
    // 只有消费端提交并核对批次后，才允许持久化 nextOffset。
    yield { start, nextOffset: end, batch };
  }
}
