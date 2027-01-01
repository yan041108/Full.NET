import assert from 'node:assert/strict';
import { readFile, readdir, access, mkdtemp, rm, writeFile } from 'node:fs/promises';
import { spawnSync } from 'node:child_process';
import { tmpdir } from 'node:os';
import path from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { renderFullNetCdcStream } from '../../eng/deploy/Render-FullNetCdcStream.mjs';

const repositoryRoot = path.resolve(
  path.dirname(fileURLToPath(import.meta.url)),
  '../..'
);

async function read(relativePath) {
  return readFile(path.join(repositoryRoot, relativePath), 'utf8');
}

async function exists(relativePath) {
  try {
    await access(path.join(repositoryRoot, relativePath));
    return true;
  } catch {
    return false;
  }
}

async function readJson(relativePath) {
  return JSON.parse(await read(relativePath));
}

function pilotStream(databaseProvider) {
  const postgres = databaseProvider === 'PostgreSql';
  const oracle = databaseProvider === 'Oracle';
  const mysql = databaseProvider === 'MySql';
  const stream = name => ({
    connectorName: `sample-${name}`,
    topicPrefix: `sample.${name}.source`,
    topicName: `sample.${name}.events`,
    ...(postgres ? { slotName: `sample_${name}_slot`, publicationName: `sample_${name}_pub` } : {}),
    ...(mysql ? { serverId: name === 'formal' ? 1840172602 : 1840172601 } : {}),
  });
  return {
    databaseProvider,
    eventType: 'fullnet.organization.unit.changed',
    schemaVersion: 1,
    sourceDatabaseName: oracle ? 'FULLNETPDB' : 'fullnet_test',
    ...(postgres ? { sourceSchemaName: 'fullnet_app' } : {}),
    ...(oracle ? { sourceSchemaName: 'FULLNET_APP' } : {}),
    formal: stream('formal'),
    shadow: stream('shadow'),
  };
}

for (const provider of ['SqlServer', 'MySql', 'PostgreSql', 'Oracle']) {
  test(`${provider} renders a dedicated CDC pair with matching control bindings`, async () => {
    const spec = pilotStream(provider);
    const rendered = await renderFullNetCdcStream(spec);
    const postgres = provider === 'PostgreSql';
    const oracle = provider === 'Oracle';
    const sqlserver = provider === 'SqlServer';
    const physical = table => oracle ? table.toUpperCase() : table;
    const schema = spec.sourceSchemaName;
    const heartbeat = `${schema}.${physical('fn_messaging_cdc_heartbeat')}`;
    for (const role of ['formal', 'shadow']) {
      const { name, config } = rendered[role];
      const stream = spec[role];
      const table = physical(`fn_messaging_${role === 'formal' ? 'outbox' : 'shadow'}_event`);
      const eventTable = `${sqlserver ? 'dbo' : schema ?? spec.sourceDatabaseName}.${table}`;
      const rawTable = sqlserver ? `${spec.sourceDatabaseName}.${eventTable}` : eventTable;
      assert.equal(name, stream.connectorName);
      assert.equal(config['table.include.list'], schema ? `${eventTable},${heartbeat}` : eventTable);
      assert.equal(config['value.converter'], 'io.debezium.converters.BinaryDataConverter');
      assert.equal(config['transforms'], 'fullnet_filter,outbox');
      assert.equal(config['transforms.fullnet_filter.source.topic'], `${stream.topicPrefix}.${rawTable}`);
      assert.equal(config['transforms.fullnet_filter.heartbeat.source.topic'], schema ? `${stream.topicPrefix}.${heartbeat}` : undefined);
      assert.equal(config['transforms.fullnet_filter.event.type'], spec.eventType);
      assert.equal(config['transforms.fullnet_filter.schema.version'], '1');
      assert.equal(config['transforms.outbox.route.topic.replacement'], stream.topicName);
      assert.equal(config['transforms.outbox.table.fields.additional.placement'].includes('header:capture_generation'), role === 'shadow');
      assert.equal(config['heartbeat.interval.ms'], '1000');
      if (!postgres) {
        assert.equal(config['schema.history.internal.kafka.topic'], `${stream.topicPrefix}.schema-history`);
        assert.equal(config['schema.history.internal.kafka.topic.replication.factor'], undefined);
      }
      if (postgres) {
        assert.equal(config['heartbeat.action.query'], `UPDATE ${heartbeat} SET UpdatedAtUtc = clock_timestamp() WHERE Id = '01941f29-7c00-7000-8000-000000000001'`);
        assert.equal(config['database.dbname'], spec.sourceDatabaseName);
        assert.equal(config['plugin.name'], 'pgoutput');
        assert.equal(config['slot.name'], stream.slotName);
        assert.equal(config['publication.name'], stream.publicationName);
        assert.equal(config['publication.autocreate.mode'], 'disabled');
        assert.equal(config['database.password'], '${FULLNET_POSTGRESQL_PASSWORD}');
      } else if (oracle) {
        assert.equal(config['heartbeat.action.query'], `UPDATE ${heartbeat} SET UpdatedAtUtc = SYS_EXTRACT_UTC(SYSTIMESTAMP) WHERE Id = HEXTORAW('01941f297c0070008000000000000001')`);
        assert.equal(config['database.pdb.name'], spec.sourceDatabaseName);
        assert.equal(config['database.connection.adapter'], 'logminer');
        assert.equal(config['lob.enabled'], 'true');
        assert.equal(config['database.password'], '${FULLNET_ORACLE_PASSWORD}');
      } else if (sqlserver) {
        assert.equal(config['heartbeat.action.query'], "UPDATE dbo.fn_messaging_cdc_heartbeat SET UpdatedAtUtc = SYSUTCDATETIME() WHERE Id = '01941f29-7c00-7000-8000-000000000001'");
        assert.equal(config['database.names'], spec.sourceDatabaseName);
        assert.equal(config['database.password'], '${FULLNET_SQLSERVER_PASSWORD}');
      } else {
        assert.equal(config['heartbeat.action.query'], undefined);
        assert.equal(config['database.include.list'], spec.sourceDatabaseName);
        assert.equal(config['database.server.id'], String(stream.serverId));
        assert.equal(config['transforms.outbox.table.field.event.timestamp'], 'OccurredAtUtc');
        assert.equal(config['database.password'], '${FULLNET_MYSQL_PASSWORD}');
      }
    }
    assert.deepEqual(rendered.streamBinding, {
      EventType: spec.eventType,
      SchemaVersion: spec.schemaVersion,
      SourceDatabaseName: spec.sourceDatabaseName,
      ...(schema ? { SourceSchemaName: schema } : {}),
      ConnectorName: spec.formal.connectorName,
      ShadowConnectorName: spec.shadow.connectorName,
      TopicName: spec.formal.topicName,
      ShadowTopicName: spec.shadow.topicName,
    });
  });
}

test('dedicated CDC rendering rejects ambiguous stream resources and invalid input', async () => {
  const postgres = pilotStream('PostgreSql');
  const oracle = pilotStream('Oracle');
  const mysql = pilotStream('MySql');
  for (const [spec, message] of [
    [{ ...postgres, sourceSchemaName: 'PUBLIC' }, /sourceSchemaName/],
    [{ ...oracle, schemaVersion: 0 }, /schemaVersion/],
    [{ ...oracle, shadow: { ...oracle.shadow, connectorName: oracle.formal.connectorName } }, /distinct connectorName/],
    [{ ...postgres, shadow: { ...postgres.shadow, slotName: postgres.formal.slotName } }, /distinct slotName/],
    [{ ...postgres, shadow: { ...postgres.shadow, publicationName: '' } }, /publicationName/],
    [{ ...postgres, shadow: { ...postgres.shadow, topicPrefix: postgres.formal.topicPrefix } }, /distinct topicPrefix/],
    [{ ...oracle, shadow: { ...oracle.shadow, topicName: oracle.formal.topicName } }, /Topics must be valid and distinct/],
    [{ ...oracle, formal: { ...oracle.formal, topicName: `${oracle.shadow.topicPrefix}.schema-history` } }, /Topics must be valid and distinct/],
    [{ ...mysql, shadow: { ...mysql.shadow, serverId: mysql.formal.serverId } }, /distinct serverId/],
    [{ ...mysql, shadow: { ...mysql.shadow, serverId: 4294967296 } }, /unsigned 32-bit range/],
    [{ ...mysql, sourceDatabaseName: 'db_one,db_two' }, /single database/],
  ]) {
    await assert.rejects(renderFullNetCdcStream(spec), message);
  }
});

test('CDC render CLI keeps credentials as placeholders and emits no JSON for an invalid pair', async t => {
  const directory = await mkdtemp(path.join(tmpdir(), 'fullnet-cdc-render-'));
  t.after(() => rm(directory, { recursive: true, force: true }));
  const specPath = path.join(directory, 'stream.json');
  const script = path.join(repositoryRoot, 'eng/deploy/Render-FullNetCdcStream.mjs');
  const spec = pilotStream('Oracle');
  const run = () => spawnSync(process.execPath, [script, specPath], {
    encoding: 'utf8',
    env: { ...process.env, FULLNET_ORACLE_PASSWORD: 'unused-fixture-password' },
  });
  await writeFile(specPath, JSON.stringify(spec));
  const valid = run();
  assert.equal(valid.status, 0, valid.stderr);
  assert.doesNotMatch(valid.stdout + valid.stderr, /unused-fixture-password/);
  assert.equal(JSON.parse(valid.stdout).formal.config['database.password'], '${FULLNET_ORACLE_PASSWORD}');
  spec.shadow.topicName = spec.formal.topicName;
  await writeFile(specPath, JSON.stringify(spec));
  const invalid = run();
  assert.equal(invalid.status, 1);
  assert.equal(invalid.stdout, '');
  assert.match(invalid.stderr, /Topics must be valid and distinct/);
});

const messagingFiles = [
  'deploy/messaging/README.md',
  'deploy/messaging/compose.kafka-debezium.yml',
  'deploy/messaging/connectors/sqlserver-outbox-shadow.json',
  'deploy/messaging/connectors/mysql-outbox-shadow.json',
  'deploy/messaging/sqlserver/enable-outbox-cdc.sql',
  'deploy/messaging/sqlserver/enable-shadow-cdc.sql',
  'deploy/messaging/sqlserver/enable-heartbeat-cdc.sql',
  'deploy/messaging/sqlserver/disable-outbox-cdc.sql',
  'deploy/messaging/sqlserver/disable-shadow-cdc.sql',
  'deploy/messaging/mysql/verify-binlog.sql',
];

for (const provider of ['mysql', 'sqlserver']) {
  for (const profile of ['shadow', 'capacity']) {
    test(`${provider} ${profile} explicitly preserves raw MemoryPack bytes`, async () => {
      const { config } = await readJson(`deploy/messaging/connectors/${provider}-outbox-${profile}.json`);
      assert.equal(config['value.converter'], 'io.debezium.converters.BinaryDataConverter');
      assert.equal(config['value.converter.delegate.converter.type'], 'org.apache.kafka.connect.json.JsonConverter');
      assert.equal(config['value.converter.delegate.converter.type.schemas.enable'], 'false');
      assert.equal(config['topic.heartbeat.prefix'], `fullnet.${profile === 'shadow' ? 'dev.shadow' : 'capacity'}.internal.heartbeat.${provider}`);
      assert.equal(config['heartbeat.topics.prefix'], undefined);
      if (provider === 'mysql') assert.equal(config['heartbeat.interval.ms'], '1000');
      if (provider === 'sqlserver') {
        assert.equal(config['heartbeat.action.query'], "UPDATE dbo.fn_messaging_cdc_heartbeat SET UpdatedAtUtc = SYSUTCDATETIME() WHERE Id = '01941f29-7c00-7000-8000-000000000001'");
        assert.doesNotMatch(config['table.include.list'], /fn_messaging_cdc_heartbeat/);
      } else assert.equal(config['heartbeat.action.query'], undefined);
    });
  }
}

test('messaging CDC deploy artifacts exist', async () => {
  for (const file of messagingFiles) {
    assert.equal(await exists(file), true, `${file} missing`);
    const text = await read(file);
    assert.ok(text.trim().length > 0, `${file} empty`);
  }
});

test('compose pins Kafka 4.1.2 and Debezium 3.4.3.Final without :latest', async () => {
  const compose = await read('deploy/messaging/compose.kafka-debezium.yml');
  const connectDockerfile = await read('deploy/messaging/connect-filter/Dockerfile');
  assert.match(compose, /apache\/kafka:4\.1\.2/);
  assert.match(compose, /(?:^|\n)  connect:\r?\n    image: fullnet-debezium-connect:3\.4\.3-filter-1\r?\n    build:\r?\n      context: \.\/connect-filter\r?\n/);
  // 编译和运行过滤器的两个阶段都固定为已验收的 Debezium 基础镜像。
  const debeziumBase = 'quay.io/debezium/connect@sha256:4f807bd409b47268077e1142524f368db170560d5caceaee48a6a7a7fd288570';
  assert.deepEqual(
    connectDockerfile.split(/\r?\n/).filter(line => line.startsWith('FROM ')),
    [`FROM ${debeziumBase} AS build`, `FROM ${debeziumBase}`],
  );
  assert.doesNotMatch(compose, /image:\s*[^\n#]*:latest\b/i);
  assert.match(compose, /FULLNET_SQLSERVER_PASSWORD/);
  assert.match(compose, /FULLNET_MYSQL_PASSWORD/);
  assert.match(compose, /replace-me/);
  assert.match(compose, /fullnet\.dev\.shadow\.internal\./);
});

test('SQL Server shadow connector isolates diagnostic captures', async () => {
  const connector = await readJson(
    'deploy/messaging/connectors/sqlserver-outbox-shadow.json'
  );
  const config = connector.config;
  assert.equal(config['snapshot.mode'], 'no_data');
  assert.equal(config['table.include.list'], 'dbo.fn_messaging_shadow_event');
  assert.equal(config['capture.instance'], 'fullnet_fn_messaging_shadow_event');
  assert.match(
    config['transforms.outbox.route.topic.replacement'],
    /^\$\{FULLNET_SHADOW_TOPIC\}$/
  );
  assert.match(config['schema.history.internal.kafka.topic'], /fullnet\.dev\.shadow\.internal\./);
  assert.match(config['topic.heartbeat.prefix'], /fullnet\.dev\.shadow\.internal\./);
  assert.doesNotMatch(JSON.stringify(config), /fn_messaging_inbox_message/);
  assert.doesNotMatch(JSON.stringify(config), /fn_outbox_message/);
});

test('MySQL shadow connector requires ROW binlog semantics via runbook and scopes outbox only', async () => {
  const connector = await readJson(
    'deploy/messaging/connectors/mysql-outbox-shadow.json'
  );
  const config = connector.config;
  assert.equal(config['snapshot.mode'], 'no_data');
  assert.match(config['table.include.list'], /fn_messaging_shadow_event$/);
  assert.equal(config['transforms.outbox.table.field.event.timestamp'], 'OccurredAtUtc');
  assert.match(config['transforms.outbox.table.fields.additional.placement'], /CaptureGeneration:header:capture_generation/);
  assert.equal(config['transforms.outbox.table.op.invalid.behavior'], 'fatal');
  assert.doesNotMatch(config['table.include.list'], /fn_messaging_inbox_message/);
  assert.match(
    config['transforms.outbox.route.topic.replacement'],
    /^\$\{FULLNET_SHADOW_TOPIC\}$/
  );
  assert.match(config['schema.history.internal.kafka.topic'], /fullnet\.dev\.shadow\.internal\./);

  const verify = await read('deploy/messaging/mysql/verify-binlog.sql');
  assert.match(verify, /log_bin/);
  assert.match(verify, /binlog_format/);
  assert.match(verify, /binlog_row_image/);
  assert.match(verify, /ROW/i);
  assert.match(verify, /FULL/i);
});

for (const profile of ['shadow', 'capacity']) {
  test(`MySQL ${profile} bounds schema history to its captured outbox`, async () => {
    const { config } = await readJson(`deploy/messaging/connectors/mysql-outbox-${profile}.json`);
    assert.equal(config['database.include.list'], '${FULLNET_MYSQL_DATABASE}');
    assert.equal(config['table.include.list'], '${FULLNET_MYSQL_DATABASE}.fn_messaging_' + (profile === 'shadow' ? 'shadow' : 'outbox') + '_event');
    assert.equal(config['schema.history.internal.store.only.captured.databases.ddl'], 'true');
    assert.equal(config['schema.history.internal.store.only.captured.tables.ddl'], 'true');
    assert.equal(config['snapshot.mode'], 'no_data');
  });
}

test('SQL Server CDC scripts use stable capture instance and are not DbUp migrations', async () => {
  const enable = await read('deploy/messaging/sqlserver/enable-outbox-cdc.sql');
  const disable = await read('deploy/messaging/sqlserver/disable-outbox-cdc.sql');
  assert.match(enable, /fullnet_fn_messaging_outbox_event/);
  assert.match(enable, /sp_cdc_enable_table/);
  assert.match(enable, /fn_messaging_outbox_event/);
  assert.match(disable, /sp_cdc_disable_table/);
  assert.match(disable, /fullnet_fn_messaging_outbox_event/);

  const readme = await read('deploy/messaging/README.md');
  assert.match(readme, /NOT DbUp|not DbUp|禁止由 DbUp/i);
  assert.match(readme, /privileged|特权/i);
  assert.match(readme, /no business Consumer|无业务 Consumer/i);
  assert.match(readme, /scan|SBOM/i);
});

test('MySQL 部署预检只读全局配置，并区分行捕获、保留和源端时间观测', async () => {
  const sql = (await read('deploy/messaging/mysql/verify-binlog.sql')).replace(/--[^\n]*/gu, '');
  assert.match(sql, /SHOW GLOBAL VARIABLES/i);
  assert.doesNotMatch(sql, /\b(?:SET|INSERT|UPDATE|DELETE|CALL|ALTER|DROP|PURGE|RESET|TRUNCATE|GRANT)\b/i);
  for (const column of ['RowCapture', 'RetentionPolicy', 'GtidCheckpoint', 'TransactionTiming'])
    assert.ok(sql.includes('AS ' + column));
  assert.match(sql, /@@GLOBAL\.binlog_expire_logs_seconds\s*=\s*0\s+THEN\s+'manual_review'/i);
  assert.match(sql, /@@GLOBAL\.binlog_expire_logs_seconds\s*<\s*86400/i);
  assert.match(sql, /performance_schema_events_transactions_history_long_size BETWEEN 1 AND 10000/i);
});

test('正式与影子捕获必须校验源表绑定，并通过系统目录返回实际源表', async () => {
  for (const target of ['outbox', 'shadow']) {
    for (const verb of ['enable', 'disable']) {
      const sql = await read('deploy/messaging/sqlserver/' + verb + '-' + target + '-cdc.sql');
      assert.match(sql, /source_object_id\s*<>\s*OBJECT_ID/i);
      assert.ok(sql.includes("OBJECT_ID(N'dbo.fn_messaging_" + target + "_event'"));
      assert.ok(sql.indexOf('THROW 51001') >= 0 && sql.indexOf('THROW 51001') < sql.indexOf('sp_cdc_' + verb + '_table'));
      if (verb === 'enable') {
        assert.match(sql, /JOIN sys\.tables/i);
        assert.match(sql, /JOIN sys\.schemas/i);
      }
    }
  }
});

test('API and Worker settings keep cutover closed and the Worker on LegacyPolling', async () => {
  // 环境配置仅覆盖声明的键，按 .NET 配置路径忽略大小写，避免漏掉扁平键。
  function collectSettings(value, prefix = '', result = new Map()) {
    for (const [key, child] of Object.entries(value)) {
      const name = prefix + key.toLowerCase();
      if (child !== null && typeof child === 'object') {
        collectSettings(child, name + ':', result);
      } else {
        result.set(name, child);
      }
    }
    return result;
  }

  for (const host of ['Api', 'Worker']) {
    const directory = `src/Hosts/Full.NET.Host.${host}`;
    const base = collectSettings(await readJson(`${directory}/appsettings.json`));
    const files = await readdir(path.join(repositoryRoot, directory));
    for (const file of files.filter(name => /^appsettings(?:\..+)?\.json$/i.test(name))) {
      const source = `${directory}/${file}`;
      const settings = file === 'appsettings.json'
        ? base
        : new Map([...base, ...collectSettings(await readJson(source))]);
      assert.equal(settings.get('messaging:deliverycutover:enabled'), false, source);
      if (host === 'Worker') {
        assert.equal(settings.get('messaging:worker:mode'), 'LegacyPolling', source);
      }
    }
  }
});

test('application Helm chart does not ship Debezium or Kafka Connect images', async () => {
  const helmPaths = [
    'deploy/helm/fullnet/values.yaml',
    'deploy/helm/fullnet/values.schema.json',
    'deploy/helm/fullnet/templates/worker-deployment.yaml',
    'deploy/helm/fullnet/templates/configmap.yaml',
  ];
  for (const file of helmPaths) {
    const text = await read(file);
    assert.doesNotMatch(text, /quay\.io\/debezium/i);
    assert.doesNotMatch(text, /debezium\/connect/i);
  }
});

test('Helm accepts the HybridKafka worker mode and rejects the former delivery-owner alias', async () => {
  const schema = await readJson('deploy/helm/fullnet/values.schema.json');
  assert.deepEqual(schema.properties.worker.properties.messaging.properties.mode.enum, ['LegacyPolling', 'ShadowCdc', 'HybridKafka']);
  for (const file of ['templates/configmap.yaml', 'templates/worker-deployment.yaml', 'templates/_helpers.tpl']) {
    const text = await read(`deploy/helm/fullnet/${file}`);
    assert.match(text, /"HybridKafka"/);
    assert.doesNotMatch(text, /"CdcKafka"/);
  }
});

test('shadow CDC scripts explicitly target diagnostics outside DbUp', async () => {
  const enable = await read('deploy/messaging/sqlserver/enable-shadow-cdc.sql');
  const disable = await read('deploy/messaging/sqlserver/disable-shadow-cdc.sql');
  assert.match(enable, /fullnet_fn_messaging_shadow_event/);
  assert.match(enable, /sp_cdc_enable_table/);
  assert.match(disable, /sp_cdc_disable_table/);
  assert.doesNotMatch(enable + disable, /@source_name\s*=\s*N?'fn_messaging_outbox_event'/);
});
