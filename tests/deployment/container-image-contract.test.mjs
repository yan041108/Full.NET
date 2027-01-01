import assert from 'node:assert/strict';
import { readFile, access } from 'node:fs/promises';
import path from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';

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

test('Dockerfile exposes api/worker/migrator final targets from one SDK build', async () => {
  assert.equal(await exists('eng/docker/Dockerfile'), true);
  const dockerfile = await read('eng/docker/Dockerfile');
  assert.match(dockerfile, /AS build/);
  assert.match(dockerfile, /AS api/);
  assert.match(dockerfile, /AS worker/);
  assert.match(dockerfile, /AS migrator/);
  assert.match(dockerfile, /USER \$APP_UID/);
  assert.match(dockerfile, /Full\.NET\.Host\.Api\.dll/);
  assert.match(dockerfile, /Full\.NET\.Host\.Worker\.dll/);
  assert.match(dockerfile, /Full\.NET\.Host\.Migrator\.dll/);
  assert.match(dockerfile, /dotnet publish src\/Hosts\/Full\.NET\.Host\.Migrator\/[^\n]+[\s\S]*?\/p:PublishAot=false/);
  assert.match(dockerfile, /SOURCE_COMMIT/);
  assert.match(dockerfile, /mcr\.microsoft\.com\/dotnet\/sdk:\$\{DOTNET_VERSION\}/);
  const runtimeVersion = /^ARG ASPNET_RUNTIME_VERSION=11\.0\.(\d+)$/mu.exec(dockerfile);
  assert.ok(runtimeVersion && Number(runtimeVersion[1]) >= 0, '基础运行时必须包含 CVE-2026-114147 修复');
  for (const host of ['api', 'worker', 'migrator'])
    assert.ok(dockerfile.includes('FROM mcr.microsoft.com/dotnet/aspnet:${ASPNET_RUNTIME_VERSION} AS ' + host));
});

test('OCI packer and import verification use the current .NET 11 runtime baseline', async () => {
  const packer = await read('eng/deploy/ubuntu/Pack-OciImage.py');
  assert.match(packer, /ASPNET_RUNTIME_TAG = "11\.0"/);
  assert.doesNotMatch(packer, /manifests\/10\.0/);

  const importWorkflow = await read('.github/workflows/linux-oci-import.yml');
  assert.match(importWorkflow, /eng\/deploy\/ubuntu\/Verify-CandidateEvidence\.py/);
  assert.match(importWorkflow, /runtime_evidence\.verify_runtime_discovery\(runtimes\.splitlines\(\)\)/);
  assert.match(importWorkflow, /net11\+aspnet11/);
  assert.doesNotMatch(importWorkflow, /net10\+aspnet10|10\\\.0\\\.\\d\+/);
  const verifier = await read('eng/deploy/ubuntu/Verify-CandidateEvidence.py');
  assert.match(verifier, /Microsoft\\\.\(NETCore\|AspNetCore\)\\\.App 11\\\.0\\\.\[0-9\]\+/);
});

test('SQL Server candidate workflow runs the affinity fixture safeguards', async () => {
  const workflow = await read('.github/workflows/linux-oci-import.yml');
  assert.match(workflow, /if: inputs\.verify_hosts && inputs\.host_provider == 'SqlServer'\s+run: python3 -O tests\/deployment\/oci_sqlserver_affinity_test\.py/);
});

test('OCI import workflow runs candidate evidence safeguards before importing', async () => {
  const workflow = (await read('.github/workflows/linux-oci-import.yml')).replaceAll('\r\n', '\n');
  const safeguard = workflow.indexOf('      - name: Verify candidate evidence safeguards\n');
  const importer = workflow.indexOf('      - name: Import and inspect only the candidate images');
  const nextStep = workflow.indexOf('\n      - name: ', safeguard + 1);
  assert.ok(safeguard >= 0 && nextStep > safeguard && importer > nextStep);
  const verificationStep = workflow.slice(safeguard, nextStep);
  assert.match(verificationStep, /^ *(?:run: )?python3 -O tests\/deployment\/candidate_evidence_test\.py$/mu);
  assert.doesNotMatch(verificationStep, /^ {8}(?:if|continue-on-error):/mu);
});

test('container image contract runner exists for post-build verification', async () => {
  assert.equal(
    await exists('scripts/testing/run-container-image-contracts.mjs'),
    true
  );
  const script = await read(
    'scripts/testing/run-container-image-contracts.mjs'
  );
  assert.match(script, /Config\.User/);
  assert.match(script, /dotnet --info|--info/);
  assert.match(script, /fullnet-api:/);
  assert.match(script, /fullnet-worker:/);
  assert.match(script, /fullnet-migrator:/);
});
