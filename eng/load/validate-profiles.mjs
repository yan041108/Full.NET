#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { databaseProviders } from './k6/lib/providers.mjs';

const root = path.dirname(fileURLToPath(import.meta.url));
const profilesDir = path.join(root, 'profiles');
const required = ['2k.json', 'soak.json'];
const order = ['2k', 'soak'];
const errors = [];

for (const file of required) {
  const full = path.join(profilesDir, file);
  if (!fs.existsSync(full)) {
    errors.push(`Missing profile ${file}`);
    continue;
  }

  const profile = JSON.parse(fs.readFileSync(full, 'utf8'));
  if (profile.treatVuAsActualInFlight === true) {
    errors.push(`${file}: must not treat VU as actual in-flight`);
  }
  if (profile.capacityStatus !== 'Capacity-not-verified') {
    errors.push(`${file}: unexecuted profiles must retain Capacity-not-verified; local acceptance requires actual run evidence`);
  }
  if (!Array.isArray(profile.executionOrderGate) || profile.executionOrderGate.join(',') !== order.join(',')) {
    errors.push(`${file}: executionOrderGate must be 2k->soak`);
  }
  if (!profile.closedLoop || !profile.openLoop) {
    errors.push(`${file}: both closed_loop and open_loop models are required`);
  }
  if (!Array.isArray(profile.providers) || profile.providers.length !== databaseProviders.length ||
      !databaseProviders.every(provider => profile.providers.includes(provider))) {
    errors.push(`${file}: list every supported database exactly once for separate certification`);
  }
  if (profile.name === '2k' && profile.targetInFlight !== 2000) {
    errors.push('2k.json: targetInFlight must be 2000');
  }
  if (profile.name === 'soak' && profile.targetInFlight !== 2000) {
    errors.push('soak.json: targetInFlight must be 2000');
  }
  for (const scenario of profile.scenariosRequired ?? []) {
    const scenarioPath = path.join(root, 'k6', 'scenarios', `${scenario}.js`);
    if (!fs.existsSync(scenarioPath)) {
      errors.push(`Missing scenario script ${scenario}.js`);
    }
  }
}

for (const retired of ['5k.json', '10k.json']) {
  if (fs.existsSync(path.join(profilesDir, retired))) {
    errors.push(`${retired}: retired after the 2000 in-flight design target; remove the profile`);
  }
}

if (errors.length > 0) {
  console.error(errors.join('\n'));
  process.exit(1);
}

console.log('Load profiles validated: closed/open loop present; VU!=in-flight; order gate 2k->soak.');
