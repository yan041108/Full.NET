import { createServer as createHttpServer } from 'node:http';
import { createConnection, createServer } from 'node:net';

// 专用网络内转发原主库连接。宿主测试通过 pg_stat_activity.client_port 指定唯一的连接。
// 代理只统计被扣住的字节数，不解析、保存或输出数据库协议内容。
const connections = new Map();
let held = null;
const postgres = createServer(client => {
  const upstream = createConnection({ host: 'pg1', port: 5432 });
  const entry = { client, upstream, bytes: 0 };
  let port;
  upstream.on('connect', () => {
    port = upstream.localPort;
    connections.set(port, entry);
  });
  client.pipe(upstream);
  upstream.on('data', data => {
    if (held === entry) {
      entry.bytes += data.length;
    } else if (!client.write(data)) {
      upstream.pause();
      client.once('drain', () => upstream.resume());
    }
  });
  upstream.on('error', () => upstream.destroy());
  upstream.on('close', () => {
    if (held !== entry) client.destroy();
  });
  client.on('error', () => client.destroy());
  client.on('close', () => {
    if (connections.get(port) === entry) connections.delete(port);
    upstream.destroy();
  });
});

const control = createHttpServer((request, response) => {
  const url = new URL(request.url, 'http://localhost');
  const hold = request.method === 'POST' && url.pathname === '/hold';
  const drop = request.method === 'POST' && url.pathname === '/drop';
  if (hold) {
    const entry = connections.get(Number(url.searchParams.get('port')));
    if (held || !entry) { response.writeHead(409).end(); return; }
    held = entry;
  } else if (drop) {
    if (!held || held.client.destroyed || held.bytes === 0) { response.writeHead(409).end(); return; }
    held.client.destroy();
    held.upstream.destroy();
    held = null;
  } else if (request.method !== 'GET' || url.pathname !== '/state') {
    response.writeHead(404).end();
    return;
  }
  response.writeHead(200, { 'content-type': 'application/json' });
  response.end(JSON.stringify({ connected: !!held && !held.client.destroyed, bytes: held?.bytes ?? 0 }));
});

postgres.listen(5432, '0.0.0.0');
control.listen(8080, '0.0.0.0');
