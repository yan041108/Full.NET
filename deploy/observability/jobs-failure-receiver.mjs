import { timingSafeEqual } from 'node:crypto';
import { appendFileSync, readFileSync, renameSync, statSync } from 'node:fs';
import { createServer } from 'node:https';

const secretDirectory = '/run/jobs-alerts';
const receiptFile = '/var/lib/jobs-alerts/receipts.ndjson';
const maxPayload = 64 * 1024;
const maxReceiptFile = 4 * 1024 * 1024;
const receiverNames = new Set(['jobs-webhook', 'verified-webhook']);
const token = readFileSync(`${secretDirectory}/token`, 'utf8').trim();
if (!token) throw new Error('Missing JOB alert receiver token.');
const authorization = Buffer.from(`Bearer ${token}`);

// 检查持久卷是否可写，再开始接受通知。写入失败时 Alertmanager 可按原策略重试。
appendFileSync(receiptFile, '', { mode: 0o600 });

function receive(body) {
  if (body.version !== '4' || !receiverNames.has(body.receiver) || body.truncatedAlerts !== 0 ||
      !Array.isArray(body.alerts) || body.alerts.length === 0 || body.alerts.length > 100) return null;

  const receipts = [];
  for (const alert of body.alerts) {
    const labels = alert?.labels ?? {};
    if (labels.alertname !== 'FullNetJobsExecutionFailed' || !['firing', 'resolved'].includes(alert.status) ||
        typeof alert.fingerprint !== 'string' || !/^[0-9a-f]{16}$/i.test(alert.fingerprint) ||
        typeof labels.job !== 'string' || !labels.job || labels.job.length > 200 ||
        (labels.namespace !== undefined && (typeof labels.namespace !== 'string' || labels.namespace.length > 63))) return null;

    // 回执只保留告警身份和状态，URL、注释、原始报文与认证信息不进入存储。
    receipts.push({ status: alert.status, fingerprint: alert.fingerprint, job: labels.job,
      namespace: labels.namespace ?? null, receivedAt: new Date().toISOString() });
  }
  return receipts.map(receipt => JSON.stringify(receipt)).join('\n') + '\n';
}

const server = createServer({
  key: readFileSync(`${secretDirectory}/tls.key`),
  cert: readFileSync(`${secretDirectory}/tls.crt`),
  minVersion: 'TLSv1.2',
  requestTimeout: 10000
}, async (request, response) => {
  if (request.method !== 'POST' || request.url !== '/alerts') return response.writeHead(404).end();
  const actual = Buffer.from(request.headers.authorization ?? '');
  if (actual.length !== authorization.length || !timingSafeEqual(actual, authorization)) {
    return response.writeHead(401).end();
  }

  const chunks = [];
  let length = 0;
  let receipts;
  try {
    for await (const chunk of request) {
      length += chunk.length;
      if (length > maxPayload) return response.writeHead(413).end();
      chunks.push(chunk);
    }
    receipts = receive(JSON.parse(Buffer.concat(chunks).toString('utf8')));
  } catch {
    return response.writeHead(400).end();
  }
  if (!receipts) return response.writeHead(400).end();

  try {
    // 单实例顺序写入，保留当前和上一份文件，限制持久卷占用。
    if ((statSync(receiptFile, { throwIfNoEntry: false })?.size ?? 0) + Buffer.byteLength(receipts) > maxReceiptFile) {
      renameSync(receiptFile, `${receiptFile}.1`);
    }
    appendFileSync(receiptFile, receipts, { mode: 0o600, flush: true });
  } catch {
    console.error('JOB alert receipt storage failed.');
    return response.writeHead(503).end();
  }
  response.writeHead(204).end();
});

server.listen(8443, '0.0.0.0');
