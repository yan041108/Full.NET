import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFile } from 'node:fs/promises';
import path from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { validateSqlNaming } from '../../scripts/naming/validate-sql-names.mjs';
import { validateUuidStorageSql } from '../../scripts/naming/validate-uuid-storage-sql.mjs';
import { validateSqlSafety } from '../../scripts/sql/validate-sql-safety.mjs';
import { validateSqlComments } from '../../scripts/database/validate-sql-comments.mjs';

const repositoryRoot = fileURLToPath(new URL('../../', import.meta.url));
const files = ['SqlServer', 'MySql', 'PostgreSql', 'Oracle', 'TiDb', 'OceanBase'].flatMap(provider =>
  ['418_MallRedemptions.sql', '419_MallReading.sql', '420_MallAppeals.sql', '421_MallRecovery.sql'].map(file =>
  path.join(repositoryRoot, 'src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations', provider, file)));
const physicalFiles = ['SqlServer', 'MySql', 'PostgreSql', 'Oracle', 'TiDb', 'OceanBase'].flatMap(provider =>
  ['439_MallPhysicalCheckout.sql', '440_PointsItemRefunds.sql'].map(file =>
  path.join(repositoryRoot, 'src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations', provider, file)));

for (const [name, check] of Object.entries({ naming: validateSqlNaming, uuid: validateUuidStorageSql,
  safety: validateSqlSafety, comments: validateSqlComments })) {
  test('数字商城迁移 ' + name, async () => {
    // 注释扫描器只解析 SQL Server 与 MySQL 语法，其他库在实际迁移路径验证。
    assert.deepEqual(await check(name === 'comments' ? files.filter(file => /[\\/](SqlServer|MySql)[\\/]/.test(file)) : files, { repositoryRoot }), []);
  });
  test('实物商城迁移 ' + name, async () => {
    assert.deepEqual(await check(name === 'comments' ? physicalFiles.filter(file => /[\\/](SqlServer|MySql)[\\/]/.test(file))
      : physicalFiles, { repositoryRoot }), []);
  });
}

test('实物迁移保留字段分隔符和分布式步骤摘要', async () => {
  for (const file of physicalFiles) {
    const sql = (await readFile(file, 'utf8')).replaceAll('\r\n', '\n');
    for (const match of sql.matchAll(/CREATE TABLE (?:IF NOT EXISTS )?[a-z_]+ \(\n([\s\S]*?)\n\)/g)) {
      const definitions = match[1].split('\n');
      assert.ok(definitions.slice(0, -1).every(line => line.endsWith(',')), file);
    }
    if (!/[\\/](?:TiDb|OceanBase)[\\/]/.test(file)) continue;
    const provider = path.basename(path.dirname(file));
    const manifest = await readFile(path.join(repositoryRoot, 'src/BuildingBlocks/Full.NET.Data.MySql', provider + '.steps'), 'utf8');
    const section = manifest.replaceAll('\r\n', '\n').split('[' + path.basename(file) + ']\n')[1]?.split('[')[0].trim().split('\n');
    const commands = sql.slice(sql.indexOf('\n') + 1).split(';\n').filter(Boolean);
    assert.ok(commands.every(command => /^CREATE TABLE fn_[a-z0-9_]+ /.test(command.trimStart())), file);
    assert.deepEqual(section, commands.map(command => createHash('sha256').update(command).digest('hex').toUpperCase()), file);
  }
});
