import assert from 'node:assert/strict';
import path from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { validateSqlNaming } from '../../scripts/naming/validate-sql-names.mjs';
import { validateUuidStorageSql } from '../../scripts/naming/validate-uuid-storage-sql.mjs';
import { validateSqlSafety } from '../../scripts/sql/validate-sql-safety.mjs';
import { validateSqlComments } from '../../scripts/database/validate-sql-comments.mjs';

const repositoryRoot = fileURLToPath(new URL('../../', import.meta.url));
const files = ['SqlServer', 'MySql', 'PostgreSql', 'Oracle', 'TiDb', 'OceanBase'].flatMap(provider =>
  ['400_PointsFoundation.sql', '412_PointsDailyTasks.sql', '414_PointsCampaignBudget.sql', '416_PointsRedemptions.sql', '422_PointsRecovery.sql', '426_PointsReferralBudgets.sql', '431_PointsReferralSettlements.sql', '433_PointsReferralAppeals.sql', '438_PointsReferralInstallments.sql'].map(file =>
  path.join(repositoryRoot, 'src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations', provider, file)));

for (const [name, check] of Object.entries({ naming: validateSqlNaming, uuid: validateUuidStorageSql,
  safety: validateSqlSafety, comments: validateSqlComments })) {
  test('积分基础迁移 ' + name, async () => {
    // 注释扫描器只解析 SQL Server 与 MySQL 语法，其他库在实际迁移路径验证。
    assert.deepEqual(await check(name === 'comments' ? files.filter(file => /[\\/](SqlServer|MySql)[\\/]/.test(file)) : files, { repositoryRoot }), []);
  });
}
