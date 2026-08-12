'use strict';

const crypto = require('crypto');
const { spawnSync } = require('child_process');
const path = require('path');

const root = path.resolve(process.argv[2] || process.cwd());
const commit = '75c44413be3d6cf2a2608cdd43b45cee37a10d78';

function git(args) {
  const result = spawnSync('git', ['-C', root, ...args], { encoding: null, windowsHide: true });
  if (result.status !== 0) {
    throw new Error(`git ${args.join(' ')} failed: ${String(result.stderr)}`);
  }
  return result.stdout;
}

function blob(relativePath) {
  return git(['show', `${commit}:${relativePath}`]);
}

function sha256(bytes) {
  return crypto.createHash('sha256').update(bytes).digest('hex');
}

const architecturePaths = git(['ls-tree', '-r', '-z', '--name-only', commit, '--', 'docs/architecture'])
  .toString('utf8')
  .split('\0')
  .filter(Boolean);
const dmCandidates = architecturePaths.filter((p) => {
  if (!p.endsWith('_v0.1.md')) return false;
  const text = blob(p).toString('utf8');
  return (text.match(/^\| DM-[0-9]+ \|/gm) || []).length === 16;
});
if (dmCandidates.length !== 1) {
  throw new Error(`Expected exactly one 16-row DM decision document, found ${dmCandidates.length}.`);
}

const groups = {
  dm: [dmCandidates[0]],
  workflow: [
    'contracts/workflow/.gitkeep',
    'contracts/workflow/README.md',
    'contracts/workflow/registries.json',
    'contracts/workflow/state-race-table.json',
    'contracts/workflow/workflow-gatea.schema.json',
    'docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md',
    'tests/contract/workflow/conformance-vectors.json',
    'tests/contract/workflow/samples/replay-mock-sink.valid.json',
  ],
  project: [
    'contracts/project-schema/.gitkeep',
    'contracts/project-schema/README.md',
    'contracts/project-schema/migration-report.schema.json',
    'contracts/project-schema/project-gatea.schema.json',
    'docs/architecture/QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md',
    'tests/contract/project-schema/conformance-vectors.json',
    'tests/contract/project-schema/samples/migration.migrated-copy.valid.json',
    'tests/contract/project-schema/samples/migration.rejected.valid.json',
    'tests/contract/project-schema/samples/project.absolute-path.reject.json',
    'tests/contract/project-schema/samples/project.current.valid.json',
    'tests/contract/project-schema/samples/project.same-major-old.input.json',
    'tests/contract/project-schema/samples/project.unknown-required.reject.json',
  ],
  protocol: [
    'contracts/platform-protocol/.gitkeep',
    'contracts/platform-protocol/README.md',
    'contracts/platform-protocol/namespaces.json',
    'contracts/platform-protocol/protocol-gatea.schema.json',
    'docs/architecture/QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md',
    'tests/contract/platform-protocol/conformance-vectors.json',
    'tests/contract/platform-protocol/samples/client-hello.valid.json',
    'tests/contract/platform-protocol/samples/diagnostic-page.valid.json',
    'tests/contract/platform-protocol/samples/major-mismatch.reject.json',
    'tests/contract/platform-protocol/samples/result-not-retained.valid.json',
  ],
};

const expected = {
  dm: '35c1ed5b12a84ee48f899cc54fc0003b78a45a0530f840c17c1c9ed41eca19c5',
  workflow: 'a31d7b3e477b046a7715dd663677e0036a006f818c22471febf3655c9358302d',
  project: '6d21b74f3d2da05e0a698ebb8200d64ce89d522a84a58dc08dea0ac0dac19f43',
  protocol: '15c58359d3396a1b0d2e200499966d042f461d0bc8a5765526313b309be08d5e',
};

for (const [name, files] of Object.entries(groups)) {
  const lines = [...new Set(files)].sort().map((p) => `${sha256(blob(p))}  ${p}`);
  const actual = sha256(Buffer.from(`${lines.join('\n')}\n`, 'utf8'));
  if (actual !== expected[name]) {
    throw new Error(`Candidate hash mismatch for ${name}: ${actual}`);
  }
}

process.stdout.write('[PASS] HASH-001: candidate commit is recoverable and all four canonical manifest hashes match.\n');
