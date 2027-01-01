import { readFile } from 'node:fs/promises';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const kafkaName = /^(?!\.{1,2}$)[A-Za-z0-9._-]{1,249}$/u;
const heartbeatPrefix = 'fullnet.cdc.internal.heartbeat';
const heartbeatId = '01941f29-7c00-7000-8000-000000000001';
const templates = new URL('../../deploy/messaging/connectors/', import.meta.url);
const providers = new Map([
  ['SqlServer', 'sqlserver'], ['MySql', 'mysql'], ['PostgreSql', 'postgresql'], ['Oracle', 'oracle'],
]);

function requireCondition(condition, message) {
  if (!condition) throw new Error(message);
}

function isName(value, pattern) {
  return typeof value === 'string' && pattern.test(value);
}

function readStream(stream, name, provider) {
  requireCondition(stream && ['connectorName', 'topicName', 'topicPrefix'].every(key => isName(stream[key], kafkaName)),
    `${name} requires a valid connectorName, topicName and topicPrefix`);
  if (provider === 'postgresql') {
    requireCondition(isName(stream.slotName, /^[a-z0-9_]{1,63}$/u)
      && isName(stream.publicationName, /^[a-z_][a-z0-9_]{0,62}$/u),
    `${name} requires a PostgreSQL slotName and publicationName`);
  }
  if (provider === 'mysql') {
    requireCondition(Number.isInteger(stream.serverId) && stream.serverId >= 1 && stream.serverId <= 4294967295,
      `${name} requires a MySQL serverId in the unsigned 32-bit range`);
  }
  return stream;
}

async function renderConnector(spec, stream, shadow, provider) {
  const profile = shadow ? 'shadow' : 'capacity';
  const { config } = JSON.parse(await readFile(new URL(`${provider}-outbox-${profile}.json`, templates), 'utf8'));
  const schema = spec.sourceSchemaName;
  const tableName = shadow ? 'fn_messaging_shadow_event' : 'fn_messaging_outbox_event';
  let sourceTable;
  switch (provider) {
    case 'sqlserver':
      config['database.names'] = spec.sourceDatabaseName;
      // SQL Server 的捕获列表使用 schema.table，Debezium 原始 Topic 还包含库名。
      sourceTable = `${spec.sourceDatabaseName}.${config['table.include.list']}`;
      break;
    case 'mysql':
      config['database.include.list'] = spec.sourceDatabaseName;
      config['database.server.id'] = String(stream.serverId);
      sourceTable = `${spec.sourceDatabaseName}.${tableName}`;
      config['table.include.list'] = sourceTable;
      break;
    case 'postgresql':
      sourceTable = `${schema}.${tableName}`;
      config['database.dbname'] = spec.sourceDatabaseName;
      config['slot.name'] = stream.slotName;
      config['publication.name'] = stream.publicationName;
      config['heartbeat.action.query'] = config['heartbeat.action.query'].replace('${FULLNET_POSTGRESQL_SCHEMA}', schema);
      break;
    case 'oracle':
      sourceTable = `${schema}.${tableName.toUpperCase()}`;
      config['database.pdb.name'] = spec.sourceDatabaseName;
      config['heartbeat.action.query'] = `UPDATE ${schema}.FN_MESSAGING_CDC_HEARTBEAT SET UpdatedAtUtc = SYS_EXTRACT_UTC(SYSTIMESTAMP) WHERE Id = HEXTORAW('${heartbeatId.replaceAll('-', '')}')`;
      break;
  }
  config['topic.prefix'] = stream.topicPrefix;
  config['topic.heartbeat.prefix'] = heartbeatPrefix;
  config['transforms'] = 'fullnet_filter,outbox';
  config['transforms.fullnet_filter.type'] = 'net.full.connect.FullNetOutboxStreamFilter';
  config['transforms.fullnet_filter.source.topic'] = `${stream.topicPrefix}.${sourceTable}`;
  config['transforms.fullnet_filter.event.type'] = spec.eventType;
  config['transforms.fullnet_filter.schema.version'] = String(spec.schemaVersion);
  config['transforms.outbox.route.topic.replacement'] = stream.topicName;
  config['errors.tolerance'] = 'none';
  config['tombstones.on.delete'] = 'false';
  if (provider === 'postgresql' || provider === 'oracle') {
    const heartbeat = `${schema}.${provider === 'oracle' ? 'FN_MESSAGING_CDC_HEARTBEAT' : 'fn_messaging_cdc_heartbeat'}`;
    config['table.include.list'] = `${sourceTable},${heartbeat}`;
    config['schema.include.list'] = schema;
    config['transforms.fullnet_filter.heartbeat.source.topic'] = `${stream.topicPrefix}.${heartbeat}`;
  }
  if (provider !== 'postgresql') {
    config['schema.history.internal.kafka.topic'] = `${stream.topicPrefix}.schema-history`;
    delete config['schema.history.internal.kafka.topic.replication.factor'];
  }
  return { name: stream.connectorName, config };
}

/**
 * 离线生成同一事件的正式与影子连接器，保留部署端的凭据占位符。
 * @param {object} spec 试点流的数据库及资源身份。
 */
export async function renderFullNetCdcStream(spec) {
  const provider = providers.get(spec?.databaseProvider);
  requireCondition(provider, 'databaseProvider must be SqlServer, MySql, PostgreSql or Oracle');
  const databasePattern = provider === 'sqlserver' || provider === 'mysql'
    ? /^[A-Za-z0-9_]+$/u : /^[^\s"'$\x00-\x1f]+$/u;
  requireCondition(isName(spec.sourceDatabaseName, databasePattern), 'sourceDatabaseName must identify a single database or Oracle PDB');
  if (provider === 'postgresql' || provider === 'oracle') {
    const schemaPattern = provider === 'postgresql' ? /^[a-z][a-z0-9_]{0,62}$/u : /^[A-Z][A-Z0-9_]{0,127}$/u;
    requireCondition(isName(spec.sourceSchemaName, schemaPattern), 'sourceSchemaName must match the database identifier case');
  }
  requireCondition(isName(spec.eventType, /^[^\s$\x00-\x1f]+$/u)
    && Number.isInteger(spec.schemaVersion) && spec.schemaVersion > 0 && spec.schemaVersion <= 2147483647,
  'eventType and a positive integer schemaVersion are required');

  const formal = readStream(spec.formal, 'formal', provider);
  const shadow = readStream(spec.shadow, 'shadow', provider);
  const exclusive = provider === 'postgresql' ? ['slotName', 'publicationName']
    : provider === 'mysql' ? ['serverId'] : [];
  for (const key of ['connectorName', 'topicPrefix', ...exclusive]) {
    requireCondition(formal[key] !== shadow[key], `formal and shadow must use distinct ${key} values`);
  }
  const connectors = await Promise.all([
    renderConnector(spec, formal, false, provider),
    renderConnector(spec, shadow, true, provider),
  ]);
  // 事件、原始表、Connect 心跳和历史 Topic 之间不能复用身份。
  const topics = connectors.flatMap(({ config }) => [
    config['transforms.outbox.route.topic.replacement'],
    config['transforms.fullnet_filter.source.topic'],
    `${heartbeatPrefix}.${config['topic.prefix']}`,
    ...['transforms.fullnet_filter.heartbeat.source.topic', 'schema.history.internal.kafka.topic']
      .filter(key => key in config).map(key => config[key]),
  ]);
  requireCondition(topics.every(topic => isName(topic, kafkaName)) && new Set(topics).size === topics.length,
    'Generated Kafka Topics must be valid and distinct');

  return {
    formal: connectors[0],
    shadow: connectors[1],
    streamBinding: {
      EventType: spec.eventType,
      SchemaVersion: spec.schemaVersion,
      SourceDatabaseName: spec.sourceDatabaseName,
      ...(provider === 'postgresql' || provider === 'oracle' ? { SourceSchemaName: spec.sourceSchemaName } : {}),
      ConnectorName: formal.connectorName,
      ShadowConnectorName: shadow.connectorName,
      TopicName: formal.topicName,
      ShadowTopicName: shadow.topicName,
    },
  };
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  try {
    requireCondition(process.argv.length === 3, 'Usage: node Render-FullNetCdcStream.mjs <stream-spec.json>');
    let spec;
    try { spec = JSON.parse(await readFile(process.argv[2], 'utf8')); }
    catch { throw new Error('Could not read the stream specification as JSON'); }
    console.log(JSON.stringify(await renderFullNetCdcStream(spec), null, 2));
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
}
