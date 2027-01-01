import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { randomBytes, randomUUID } from 'node:crypto';
import { readFile } from 'node:fs/promises';
import { setTimeout as delay } from 'node:timers/promises';
import { fileURLToPath } from 'node:url';
import { testRunEnvironment, withTestRun } from './test-run-context.mjs';

// 直接把部署脚本送入独享容器的命令行客户端，不使用宿主端口、共享数据库或部署凭据。
const root = new URL('../../', import.meta.url);
const read = file => readFile(new URL(file, root), 'utf8');
const context = process.env.DOCKER_CONTEXT ? ['--context', process.env.DOCKER_CONTEXT] : [];
function docker(args, { input, env, allowFailure = false } = {}) {
  const result = spawnSync('docker', [...context, ...args], {
    input, env: { ...testRunEnvironment(), ...env }, encoding: 'utf8', windowsHide: true, timeout: 120_000,
  });
  if (result.error) throw result.error;
  if (result.status !== 0 && !allowFailure) throw new Error(result.stdout + result.stderr);
  return result;
}

async function isolated(image, passwordName, options, client, action, command = []) {
  const name = 'fullnet-cdc-sql-' + randomUUID();
  const password = 'Db!' + randomBytes(20).toString('hex') + 'Aa1';
  const id = docker(['run', '-d', '--rm', '--name', name, '--network', 'none', '--cpus', '2',
    '-e', passwordName, ...options, image, ...command], { env: { [passwordName]: password } }).stdout.trim();
  assert.match(id, /^[a-f0-9]{64}$/);
  try {
    const execute = (input, allowFailure = false) =>
      docker(['exec', '-i', id, 'sh', '-c', client], { input, allowFailure });
    for (let attempt = 0; attempt < 90; attempt++) {
      if (execute('SELECT 1;\n', true).status === 0) {
        await action((sql, error) => {
          const result = execute(sql + '\n', Boolean(error));
          if (error) {
            assert.notEqual(result.status, 0, '预期失败的部署步骤未拒绝');
            assert.match(result.stdout + result.stderr, error);
          }
          return result.stdout.trim();
        });
        return;
      }
      await delay(1000);
    }
    throw new Error(`${image} 数据库就绪超时`);
  } finally {
    docker(['rm', '-f', id]);
  }
}

async function sqlServer() {
  const directory = 'deploy/messaging/sqlserver/';
  const migrations = 'src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/SqlServer/';
  const schema = await Promise.all(['091_MessagingOutboxInboxExpand.sql', '296_MessagingShadowCapture.sql',
    '352_MessagingCdcHeartbeat.sql'].map(file => read(migrations + file)));
  const [formal, shadow, heartbeat, stopFormal, stopShadow] = await Promise.all(
    ['enable-outbox', 'enable-shadow', 'enable-heartbeat', 'disable-outbox', 'disable-shadow']
      .map(name => read(directory + name + '-cdc.sql')));
  await isolated('mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04', 'MSSQL_SA_PASSWORD',
    ['--memory', '3g', '-e', 'ACCEPT_EULA=Y', '-e', 'MSSQL_AGENT_ENABLED=true', '-e', 'MSSQL_MEMORY_LIMIT_MB=2048'],
    'export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"; exec /opt/mssql-tools18/bin/sqlcmd -S tcp:127.0.0.1,1433 -U sa -C -b -l 3 -h -1 -W -s "|"', async run => {
      run('CREATE DATABASE cdc_preflight;');
      const db = (sql, error) => run('USE cdc_preflight;\nGO\n' + sql, error);
      db('EXEC sys.sp_cdc_enable_db;');
      db(schema.join('\nGO\n'));
      for (let pass = 1; pass <= 2; pass++) {
        assert.match(db(formal), /fullnet_fn_messaging_outbox_event\|dbo\|fn_messaging_outbox_event\|/);
        assert.match(db(shadow), /fullnet_fn_messaging_shadow_event\|dbo\|fn_messaging_shadow_event\|/);
        assert.match(db(heartbeat), /fullnet_fn_messaging_cdc_heartbeat/);
        db("IF (SELECT COUNT(*) FROM cdc.change_tables) <> 3 THROW 51000, 'unexpected capture count', 1;");
        console.log(`SQL Server 正式、影子、心跳捕获，第 ${pass} 次启用通过`);
      }
      for (const script of [stopShadow, stopShadow, stopFormal, stopFormal]) db(script);
      db("IF EXISTS (SELECT 1 FROM cdc.change_tables WHERE capture_instance <> 'fullnet_fn_messaging_cdc_heartbeat') OR (SELECT COUNT(*) FROM cdc.change_tables) <> 1 THROW 51000, 'unexpected remaining capture', 1;");
      // 模拟同名实例绑定了其他源表。启用和停用都必须拒绝，且原绑定不得被删除或改写。
      for (const [key, enable, disable] of [['outbox', formal, stopFormal], ['shadow', shadow, stopShadow]]) {
        const capture = 'fullnet_fn_messaging_' + key + '_event';
        db(`CREATE TABLE dbo.other_${key} (Id int NOT NULL PRIMARY KEY);
            EXEC sys.sp_cdc_enable_table @source_schema=N'dbo', @source_name=N'other_${key}',
              @role_name=NULL, @capture_instance=N'${capture}', @supports_net_changes=0;`);
        db(enable, /51001/);
        db(disable, /51001/);
        db(`IF NOT EXISTS (SELECT 1 FROM cdc.change_tables WHERE capture_instance='${capture}'
              AND source_object_id=OBJECT_ID('dbo.other_${key}')) THROW 51000, 'binding changed', 1;`);
      }
      console.log('SQL Server 重复停用、保留心跳和错绑拒绝通过');
    });
}

async function mysql() {
  const verify = await read('deploy/messaging/mysql/verify-binlog.sql');
  const client = 'export MYSQL_PWD="$MYSQL_ROOT_PASSWORD"; exec mysql --protocol=TCP -h127.0.0.1 -uroot --connect-timeout=3 --batch --skip-column-names';
  const runMySql = (command, action) => isolated('mysql:8.0', 'MYSQL_ROOT_PASSWORD',
    ['--memory', '1536m'], client, action, ['--log-bin=mysql-bin', '--server-id=37651', '--binlog-format=ROW', ...command]);
  const summary = (run, sql = '') => run(sql + '\n' + verify).split(/\r?\n/u).at(-1).split('\t');
  await runMySql(['--gtid-mode=OFF', '--binlog-row-image=MINIMAL', '--binlog-expire-logs-seconds=43200',
    '--performance-schema-consumer-events-transactions-history-long=OFF'], run => {
    assert.deepEqual(summary(run), ['blocked', 'below_24h', 'unknown', 'unknown']);
    // 会话改为 FULL 不能掩盖全局 MINIMAL。关闭自动过期也不能冒充无限可恢复。
    assert.deepEqual(summary(run, "SET SESSION binlog_row_image='FULL'; SET GLOBAL binlog_expire_logs_seconds=0;"),
      ['blocked', 'manual_review', 'unknown', 'unknown']);
    console.log('MySQL 非完整行、低保留、关闭自动过期及缺失时间证据验证通过');
  });
  await runMySql(['--gtid-mode=ON', '--enforce-gtid-consistency=ON', '--binlog-row-image=FULL',
    '--binlog-expire-logs-seconds=86400', '--performance-schema-consumer-events-transactions-history-long=ON',
    '--performance-schema-instrument=transaction=ON', '--performance-schema-events-transactions-history-long-size=10000'], run => {
    run('CREATE DATABASE cdc_preflight; CREATE TABLE cdc_preflight.probe (Id int PRIMARY KEY); INSERT INTO cdc_preflight.probe VALUES (1);');
    const configured = ['configured', 'at_least_24h', 'configured', 'configured'];
    assert.deepEqual(summary(run), configured);
    assert.deepEqual(summary(run), configured);
    run("UPDATE performance_schema.setup_instruments SET TIMED='NO' WHERE NAME='transaction';");
    assert.deepEqual(summary(run), [...configured.slice(0, 3), 'unknown']);
    run("UPDATE performance_schema.setup_instruments SET TIMED='YES' WHERE NAME='transaction';");
    assert.deepEqual(summary(run), configured);
    console.log('MySQL 24 小时边界、GTID、关闭计时与恢复验证通过');
  });
}

const provider = process.argv[2] ?? 'both';
if (!['sqlserver', 'mysql', 'both'].includes(provider)) throw new Error('参数仅支持 sqlserver、mysql 或 both。');
await withTestRun({ cwd: fileURLToPath(root), heavy: true, timeoutMs: 90 * 60_000 }, async () => {
  if (provider !== 'mysql') await sqlServer();
  if (provider !== 'sqlserver') await mysql();
});
