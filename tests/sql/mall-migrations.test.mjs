import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import path from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { validateSqlNaming } from '../../scripts/naming/validate-sql-names.mjs';
import { validateUuidStorageSql } from '../../scripts/naming/validate-uuid-storage-sql.mjs';
import { validateSqlSafety } from '../../scripts/sql/validate-sql-safety.mjs';
import { validateSqlComments } from '../../scripts/database/validate-sql-comments.mjs';

const repositoryRoot = fileURLToPath(new URL('../../', import.meta.url));
const files = ['SqlServer', 'MySql', 'PostgreSql', 'Oracle'].flatMap(provider =>
  ['418_MallRedemptions.sql', '419_MallReading.sql', '420_MallAppeals.sql', '421_MallRecovery.sql'].map(file =>
  path.join(repositoryRoot, 'src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations', provider, file)));
const physicalFiles = ['SqlServer', 'MySql', 'PostgreSql', 'Oracle'].flatMap(provider =>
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

test('实物迁移保留字段分隔符', async () => {
  for (const file of physicalFiles) {
    const sql = (await readFile(file, 'utf8')).replaceAll('\r\n', '\n');
    for (const match of sql.matchAll(/CREATE TABLE (?:IF NOT EXISTS )?[a-z_]+ \(\n([\s\S]*?)\n\)/g)) {
      const definitions = match[1].split('\n');
      assert.ok(definitions.slice(0, -1).every(line => line.endsWith(',')), file);
    }
  }
});
