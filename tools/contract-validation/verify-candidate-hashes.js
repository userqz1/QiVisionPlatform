'use strict';

const crypto = require('crypto');
const { spawnSync } = require('child_process');
const path = require('path');

const root = path.resolve(process.argv[2] || process.cwd());
const commit = '782284a2c7eadea5e3d0a177750276304b0e969c';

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
    'tests/contract/workflow/samples/publication-admission.accepted.valid.json',
    'tests/contract/workflow/samples/publication-admission.rejected.valid.json',
    'tests/contract/workflow/samples/publication-completion.committed.valid.json',
    'tests/contract/workflow/samples/publication-completion.incomplete.valid.json',
    'tests/contract/workflow/samples/replay-mock-sink.valid.json',
    'tests/contract/workflow/samples/run-fact.state-typo.schema-reject.json',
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
    'tests/contract/project-schema/samples/project.absolute-path.schema-reject.json',
    'tests/contract/project-schema/samples/project.current.valid.json',
    'tests/contract/project-schema/samples/project.same-major-old.input.json',
    'tests/contract/project-schema/samples/project.unknown-required.schema-reject.json',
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
    'tests/contract/platform-protocol/samples/major-mismatch.behavior-reject.json',
    'tests/contract/platform-protocol/samples/result-not-retained.valid.json',
  ],
};

const expected = {
  dm: '11794c180d6129a00e47a2037f16e8e2b0fbcf7974cadaef100950a40de2838d',
  workflow: '46ba2442444bf4abb360e6c1bfab316aa1bb22d66c8cadf584b931f094bda7b1',
  project: '755d72bd4b4cef71f2159ae6322b323314459098b88cd4a98c67c7ee00ccb18c',
  protocol: 'a8d06aec204f4727ca1630182fc436aa4b4693dc02ff0fc3c9076b5c0a2faecf',
};

for (const [name, files] of Object.entries(groups)) {
  const lines = [...new Set(files)].sort().map((p) => `${sha256(blob(p))}  ${p}`);
  const actual = sha256(Buffer.from(`${lines.join('\n')}\n`, 'utf8'));
  if (actual !== expected[name]) {
    throw new Error(`Candidate hash mismatch for ${name}: ${actual}`);
  }
}

process.stdout.write('[PASS] HASH-001: candidate commit is recoverable and all four canonical manifest hashes match.\n');
