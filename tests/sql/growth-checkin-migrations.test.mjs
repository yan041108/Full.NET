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
  ['401_GrowthCheckin.sql', '402_GrowthDailyTasks.sql', '403_IdentityInteractiveLogin.sql', '404_GrowthActivation.sql', '405_GrowthCampaigns.sql', '406_GrowthRecovery.sql', '407_GrowthLoginEntry.sql', '408_GrowthSettlement.sql', '409_GrowthActivationIdentity.sql', '410_GrowthMergeCases.sql', '411_GrowthLearning.sql', '413_GrowthCampaignBudget.sql', '415_GrowthEligibility.sql', '423_GrowthPromoters.sql', '424_GrowthReferralLinks.sql', '425_GrowthReferralAttribution.sql', '427_GrowthReferralCommitments.sql', '428_GrowthReferralChannels.sql', '429_GrowthReferralRetention.sql', '430_GrowthReferralObservations.sql', '432_GrowthReferralSettlementDispatch.sql', '434_GrowthReferralCases.sql', '436_TenancyProductReferralFeed.sql', '437_GrowthReferralInstallments.sql'].map(file =>
  path.join(repositoryRoot, 'src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations', provider, file)));
for (const provider of ['SqlServer', 'MySql', 'PostgreSql', 'Oracle', 'TiDb', 'OceanBase']) {
  files.push(path.join(repositoryRoot, 'src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations', provider, '442_GrowthIncentives.sql'));
}

for (const [name, check] of Object.entries({ naming: validateSqlNaming, uuid: validateUuidStorageSql,
  safety: validateSqlSafety, comments: validateSqlComments })) {
  test('增长任务及交互登录迁移 ' + name, async () => {
    // 注释扫描器只解析 SQL Server 与 MySQL 语法，其他库在实际迁移路径验证。
    assert.deepEqual(await check(name === 'comments' ? files.filter(file => /[\\/](SqlServer|MySql)[\\/]/.test(file)) : files, { repositoryRoot }), []);
  });
}
