import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const sampleRoot = 'samples/enterprise-request/src/Full.NET.Modules.EnterpriseRequest';

/** 在独立验收应用中显式装配冻结的企业申请样例及其迁移，只编辑应用拥有的入口。 */
export function attachEnterpriseRequestSample(appRoot, applicationName) {
  const manifest = JSON.parse(readFileSync(join(appRoot, 'framework-manifest.json'), 'utf8'));
  const projectFile = `${sampleRoot}/Full.NET.Modules.EnterpriseRequest.csproj`;
  assert.ok(manifest.managedFiles[projectFile], 'missing frozen sample project');
  for (const provider of ['SqlServer', 'MySql']) {
    assert.ok(manifest.managedFiles[`${sampleRoot}/Migrations/${provider}/006_EnterpriseRequestApprovalRepair.sql`],
      `missing frozen sample approval repair migration for ${provider}`);
  }

  const composition = join(appRoot, 'src', `${applicationName}.Composition`);
  const project = join(composition, `${applicationName}.Composition.csproj`);
  const catalog = join(composition, 'ApplicationModuleCatalog.cs');
  const migrator = join(appRoot, 'src', `${applicationName}.Host.Migrator`);
  const program = join(migrator, 'Program.cs');
  const source = readFileSync(project, 'utf8');
  const group = [...source.matchAll(/<ItemGroup>\s*<ProjectReference\b[\s\S]*?<\/ItemGroup>/gu)];
  assert.equal(group.length, 1, 'the application must have one standard project-reference group');
  const modules = readFileSync(catalog, 'utf8');
  const emptyCatalog = /private static IReadOnlyList<IFullNetModule> CreateModules\(\) =>\s*\[\s*\];/gu;
  assert.equal([...modules.matchAll(emptyCatalog)].length, 1, 'the sample requires an empty application catalog');
  const migratorSource = readFileSync(program, 'utf8');
  const registration = 'return await FullNetMigratorHost.RunAsync(builder, args);';
  assert.equal(migratorSource.split(registration).length, 2, 'the application migrator entry point is missing');

  writeFileSync(project, source.replace(group[0][0], group[0][0].replace('</ItemGroup>',
    `  <ProjectReference Include="../../framework/fullnet/${projectFile}" />\n  </ItemGroup>`)));
  writeFileSync(catalog, modules.replace(emptyCatalog, `private static IReadOnlyList<IFullNetModule> CreateModules() =>
    [
        new Full.NET.Modules.EnterpriseRequest.EnterpriseRequestModule(),
    ];`));
  writeFileSync(program, 'using Microsoft.Extensions.DependencyInjection;\n' + migratorSource.replace(registration,
    `builder.Services.AddSingleton<Full.NET.Migrations.DbUp.DbUpMigrationRunner>();
builder.Services.AddSingleton<Full.NET.Migrations.DbUp.IDatabaseMigrationRunner, EnterpriseRequestSampleMigrationRunner>();
${registration}`));
  writeFileSync(join(migrator, 'EnterpriseRequestSampleMigrationRunner.cs'),
    readFileSync(new URL('./fixtures/enterprise-request-sample-migration.cs.fixture', import.meta.url)));
}
