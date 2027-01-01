import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import test from 'node:test';
import { runBuild } from '../../scripts/testing/run-build-with-resources.mjs';
import { projectCompositionSource } from '../../scripts/templates/project-preset-composition.mjs';
import { VALID_PRESETS, resolvePresetModules } from '../../scripts/templates/preset-modules.mjs';

const root = resolve('src/Composition/Full.NET.Composition');
const read = file => readFileSync(join(root, file), 'utf8');
const files = { selection: 'FullNetModuleSelection.cs', catalog: 'FullNetModuleCatalog.cs', project: 'Full.NET.Composition.csproj' };
const source = Object.fromEntries(Object.entries(files).map(([key, file]) => [key, read(file)]));
const xmlPath = path => path.replaceAll('&', '&amp;').replaceAll('"', '&quot;');

// 只投影四个组合根，各自引用工作区真实模块。通过同一解决方案构建，共用依赖和资源配额。
function writeProjection(directory, preset) {
  const workspace = join(directory, preset);
  mkdirSync(workspace);
  const names = resolvePresetModules(preset);
  const projection = projectCompositionSource(source, names);
  for (const file of readdirSync(root).filter(name => name.endsWith('.cs'))) {
    writeFileSync(join(workspace, file), file === files.selection ? projection.selection :
      file === files.catalog ? projection.catalog : read(file));
  }
  const project = projection.project.replace(/<ProjectReference Include="([^"]+)"/gu,
    (_, path) => '<ProjectReference Include="' + xmlPath(resolve(root, path.replaceAll('\\', '/'))) + '"')
    .replace('<ItemGroup>', '<PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>\n  <ItemGroup>');
  const projectName = 'FullNetPreset' + preset;
  const projectPath = join(workspace, projectName + '.csproj');
  writeFileSync(projectPath, project);
  writeFileSync(join(workspace, 'Program.cs'), `
using Full.NET.Composition;
using Full.NET.Modularity.Modules;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
    ["FullNet:Modules:Preset"] = "${preset}"
}).Build();
foreach (var role in new[] { FullNetHostProfile.Api, FullNetHostProfile.Worker, FullNetHostProfile.Migrator })
{
    var services = new ServiceCollection();
    services.AddFullNetApplicationModules(config, role);
    using var provider = services.BuildServiceProvider();
    if (role == FullNetHostProfile.Api)
    {
    var actual = provider.GetRequiredService<FullNetModuleRegistry>().GetOrderedModules().Select(m => m.Name);
    if (!actual.Order().SequenceEqual(new[] { ${names.map(name => JSON.stringify(name)).join(', ')} }.Order()))
        throw new InvalidOperationException("Unexpected module closure");
    }
}
Console.WriteLine("PASS composition ${preset}");`);
  return { workspace, projectName, preset };
}

test('projected presets build against real modules', async t => {
  const directory = mkdtempSync(join(tmpdir(), 'fullnet-composition-'));
  const output = join(directory, 'output');
  try {
    // 临时项目在仓库外，必须显式继承中央传递版本锁定和构建检查，不能改变产品依赖图。
    for (const name of ['Directory.Build.props', 'Directory.Packages.props', 'Directory.Build.targets']) {
      writeFileSync(join(directory, name), '<Project><Import Project="' + xmlPath(resolve(name)) + '" /></Project>');
    }
    const projections = [...VALID_PRESETS].map(preset => writeProjection(directory, preset));
    const solution = join(directory, 'Projections.slnx');
    const projects = projections.map(({ preset, projectName }) =>
      `  <Project Path="${preset}/${projectName}.csproj" />`);
    writeFileSync(solution, ['<Solution>', ...projects, '</Solution>'].join('\n'));
    await runBuild(['--isolated-output', output, '--cpu', '2', '--memory-gib', '4', '--',
      'dotnet', 'build', solution, '-c', 'Release', '-v', 'quiet', '-m:2', '--disable-build-servers']);
    for (const { workspace, projectName, preset } of projections) {
      await t.test(`${preset} registers API, Worker and Migrator`, () => {
        const result = spawnSync('dotnet', [join(output, 'bin', projectName, 'release', projectName + '.dll')],
          { cwd: workspace, encoding: 'utf8', timeout: 60000, windowsHide: true });
        assert.equal(result.status, 0, result.stderr || result.stdout || result.error?.message);
        assert.match(result.stdout, /PASS composition/u);
      });
    }
  } finally {
    rmSync(directory, { recursive: true, force: true });
  }
});
