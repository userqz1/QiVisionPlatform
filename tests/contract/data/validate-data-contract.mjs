import { readFile, readdir } from 'node:fs/promises';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, '../../..');
const contractDir = join(root, 'contracts', 'data');
const samplesDir = join(here, 'samples');
const dcPath = join(root, 'docs', 'architecture', 'QiVision_Data_Contract_Specification_v1.0.md');
const dmPath = join(root, 'docs', 'architecture', 'QiVision_数据模型与数据管理架构_v0.1.md');
const workflowSamplePath = join(root, 'tests', 'contract', 'workflow', 'samples', 'replay-mock-sink.valid.json');
const fatalUtf8 = new TextDecoder('utf-8', { fatal: true });

const failures = [];
const checks = [];
function check(condition, message) {
  if (!condition) failures.push(message);
}
function pass(name, detail) { checks.push({ name, detail }); }
async function bytesText(path) { return fatalUtf8.decode(await readFile(path)); }
async function json(path) {
  try { return JSON.parse(await bytesText(path)); }
  catch (error) { failures.push(`JSON parse failed: ${relative(root, path)}: ${error.message}`); return null; }
}
async function walk(dir) {
  const result = [];
  for (const entry of await readdir(dir, { withFileTypes: true })) {
    const path = join(dir, entry.name);
    if (entry.isDirectory()) result.push(...await walk(path));
    else result.push(path);
  }
  return result;
}
function resolvePointer(document, pointer) {
  if (!pointer.startsWith('#/')) return undefined;
  return pointer.slice(2).split('/').map(x => x.replaceAll('~1', '/').replaceAll('~0', '~'))
    .reduce((value, key) => value?.[key], document);
}
function collectRefs(value, refs = []) {
  if (Array.isArray(value)) value.forEach(item => collectRefs(item, refs));
  else if (value && typeof value === 'object') {
    if (typeof value.$ref === 'string') refs.push(value.$ref);
    Object.values(value).forEach(item => collectRefs(item, refs));
  }
  return refs;
}
function canonical(value) {
  if (Array.isArray(value)) return `[${value.map(canonical).join(',')}]`;
  if (value && typeof value === 'object') return `{${Object.keys(value).sort().map(k => `${JSON.stringify(k)}:${canonical(value[k])}`).join(',')}}`;
  return JSON.stringify(value);
}
function definedString(value) { return typeof value === 'string' && value.length > 0; }

function schemaIssues(instance, schema, document, path = '$') {
  if (schema === false) return [`${path}: forbidden by schema`];
  if (schema === true || !schema) return [];
  if (schema.$ref) return schemaIssues(instance, resolvePointer(document, schema.$ref), document, path);
  if (schema.oneOf) {
    const matches = schema.oneOf.filter(branch => schemaIssues(instance, branch, document, path).length === 0).length;
    return matches === 1 ? [] : [`${path}: expected exactly one oneOf match, got ${matches}`];
  }
  const issues = [];
  const actualType = Array.isArray(instance) ? 'array' : instance === null ? 'null' : typeof instance;
  const typeMatches = !schema.type ||
    (schema.type === 'object' && actualType === 'object') ||
    (schema.type === 'array' && actualType === 'array') ||
    (schema.type === 'integer' && typeof instance === 'number' && Number.isInteger(instance)) ||
    (schema.type === 'number' && typeof instance === 'number' && Number.isFinite(instance)) ||
    (schema.type === actualType);
  if (!typeMatches) return [`${path}: expected ${schema.type}, got ${actualType}`];
  if (Object.hasOwn(schema, 'const') && canonical(instance) !== canonical(schema.const)) issues.push(`${path}: const mismatch`);
  if (schema.enum && !schema.enum.some(value => canonical(value) === canonical(instance))) issues.push(`${path}: value absent from enum`);
  if (typeof instance === 'string') {
    if (schema.minLength !== undefined && instance.length < schema.minLength) issues.push(`${path}: shorter than minLength`);
    if (schema.maxLength !== undefined && instance.length > schema.maxLength) issues.push(`${path}: longer than maxLength`);
    if (schema.pattern && !(new RegExp(schema.pattern)).test(instance)) issues.push(`${path}: pattern mismatch`);
  }
  if (typeof instance === 'number') {
    if (schema.minimum !== undefined && instance < schema.minimum) issues.push(`${path}: below minimum`);
    if (schema.maximum !== undefined && instance > schema.maximum) issues.push(`${path}: above maximum`);
  }
  if (Array.isArray(instance)) {
    if (schema.minItems !== undefined && instance.length < schema.minItems) issues.push(`${path}: fewer than minItems`);
    if (schema.maxItems !== undefined && instance.length > schema.maxItems) issues.push(`${path}: more than maxItems`);
    instance.forEach((item, index) => {
      const itemSchema = index < (schema.prefixItems?.length ?? 0) ? schema.prefixItems[index] : schema.items;
      if (itemSchema !== undefined) issues.push(...schemaIssues(item, itemSchema, document, `${path}[${index}]`));
    });
  }
  if (instance && actualType === 'object' && !Array.isArray(instance)) {
    for (const key of schema.required ?? []) if (!Object.hasOwn(instance, key)) issues.push(`${path}: missing required ${key}`);
    for (const [key, value] of Object.entries(instance)) {
      if (schema.properties?.[key]) issues.push(...schemaIssues(value, schema.properties[key], document, `${path}.${key}`));
      else if (schema.additionalProperties === false) issues.push(`${path}: additional property ${key}`);
      else if (schema.additionalProperties && typeof schema.additionalProperties === 'object') issues.push(...schemaIssues(value, schema.additionalProperties, document, `${path}.${key}`));
    }
  }
  return issues;
}

const registry = await json(join(contractDir, 'data-type-registry.json'));
const dataSchema = await json(join(contractDir, 'data-gatea.schema.json'));
const bufferSchema = await json(join(contractDir, 'buffer-view-gatea.schema.json'));
const openEncodings = await json(join(contractDir, 'open-encodings.json'));
const suite = await json(join(here, 'conformance-vectors.json'));
const dcText = await bytesText(dcPath);
const dmText = await bytesText(dmPath);
const typeById = new Map((registry?.types ?? []).map(type => [type.data_type_id, type]));

const rules = {
  DATA_TYPE_REGISTERED(subject) {
    return subject.object_kind !== 'data-object' || typeById.has(subject.header?.type_id);
  },
  HEADER_TIME_COMPLETE(subject) {
    if (subject.object_kind !== 'data-object') return true;
    const h = subject.header ?? {};
    return Number.isInteger(h.event_time_ns) && definedString(h.clock_domain_id) && definedString(h.time_quality) && definedString(h.event_time_semantics);
  },
  METADATA_NO_CORE_SHADOW(subject) {
    if (subject.object_kind !== 'data-object') return true;
    const core = new Set(['data_id','type_id','stream_id','sequence_id','event_time_ns','clock_domain_id','time_quality','event_time_semantics','coordinate_frame','producer','lineage']);
    return !Object.keys(subject.header?.metadata ?? {}).some(key => core.has(key));
  },
  LINEAGE_DIRECT_INPUT(subject) {
    if (subject.object_kind !== 'data-object') return true;
    return (subject.header?.lineage ?? []).every(entry => definedString(entry.role) && definedString(entry.data_ref?.data_id));
  },
  PIXEL_METRIC_SEPARATION(subject) {
    if (subject.object_kind !== 'type-registration-proposal') return true;
    const authority = typeById.get(subject.data_type_id);
    if (!authority || !['qivision.data.pixel-point2d','qivision.data.metric-point2d','qivision.data.pixel-pose2d','qivision.data.metric-pose2d'].includes(subject.data_type_id)) return true;
    return subject.coordinate_space === authority.coordinate_space && subject.coordinate_unit === authority.coordinate_unit && subject.length_unit === authority.length_unit;
  },
  DEPTH_NAN_ONLY(subject) {
    return subject.object_kind !== 'type-registration-proposal' || subject.data_type_id !== 'qivision.data.depth-map' || subject.invalid_value_policy === 'nan-only-depth';
  },
  POINTCLOUD_INVALID_POLICY(subject) {
    return subject.object_kind !== 'type-registration-proposal' || subject.data_type_id !== 'qivision.data.point-cloud' || subject.invalid_value_policy === 'organized-xyz-nan-unorganized-omit';
  },
  TRANSFORM_CONVENTION(subject) {
    if (subject.object_kind !== 'transform') return true;
    return subject.direction === 'T_target_source' && subject.vector_convention === 'column-vector' && subject.translation_mm?.length === 3 && subject.rotation_xyzw?.length === 4 && subject.rotation_xyzw.some(x => x !== 0);
  },
  PROFILE_PREBOUND(subject) {
    if (subject.object_kind !== 'comparison-profile') return true;
    return definedString(subject.profile_id) && definedString(subject.version) && definedString(subject.content_hash);
  },
  NO_GLOBAL_TOLERANCE(subject) {
    if (subject.object_kind !== 'comparison-profile') return true;
    return !Object.hasOwn(subject, 'global_tolerance');
  },
  NOT_COMPARABLE_NO_PASS(subject) {
    return subject.object_kind !== 'comparison-assertion' || subject.profile?.rule !== 'not_comparable' || subject.claimed_result !== 'PASS';
  },
  BUFFER_HANDLE_NOT_AUTHORITY(subject) {
    return subject.object_kind !== 'buffer-handle' || subject.access_authority === false;
  },
  BUFFER_VIEW_REQUIRES_LEASE(subject) {
    return subject.object_kind !== 'buffer-view' || definedString(subject.lease_ref);
  },
  BUFFER_RANGE_BOUNDS(subject) {
    if (subject.object_kind !== 'buffer-view') return true;
    if (!Array.isArray(subject.shape) || !Array.isArray(subject.byte_strides) || subject.shape.length !== subject.byte_strides.length) return false;
    const offset = BigInt(subject.byte_offset ?? -1);
    const length = BigInt(subject.valid_byte_length ?? -1);
    const element = BigInt(subject.element_size_bytes ?? -1);
    if (offset < 0n || length < 1n || element < 1n) return false;
    let last = offset;
    for (let i = 0; i < subject.shape.length; i += 1) last += BigInt(subject.shape[i] - 1) * BigInt(subject.byte_strides[i]);
    return last + element <= offset + length && (subject.planes ?? []).every(p => BigInt(p.byte_offset) + BigInt(p.valid_byte_length) <= offset + length);
  },
  BUFFER_SCOPE_MATCH(subject) {
    if (subject.object_kind !== 'buffer-access-bundle') return true;
    const { handle, lease, view } = subject;
    return handle.handle_id === lease.handle_ref && handle.handle_id === view.handle_ref && lease.lease_id === view.lease_ref &&
      handle.generation_token === lease.generation_token && handle.generation_token === view.generation_token &&
      handle.runtime_epoch === lease.runtime_epoch && handle.runtime_epoch === view.runtime_epoch && lease.state === 'active';
  },
  PUBLISHED_READ_ONLY(subject) {
    return subject.object_kind !== 'buffer-access-bundle' || subject.usage !== 'published-data-object' || (subject.lease?.access_mode === 'read-only' && subject.view?.mapping_access === 'read-only');
  }
};

function validationFailures(subject, disabledRule) {
  return Object.entries(rules).filter(([name, fn]) => name !== disabledRule && !fn(subject)).map(([name]) => name);
}

// JSON parse, strict UTF-8 and internal schema reference integrity.
for (const path of (await walk(contractDir)).filter(path => path.endsWith('.json'))) await json(path);
for (const path of (await walk(here)).filter(path => path.endsWith('.json'))) await json(path);
for (const [name, schema] of [['data', dataSchema], ['buffer', bufferSchema]]) {
  check(schema?.$schema === 'https://json-schema.org/draft/2020-12/schema', `${name} schema must declare JSON Schema 2020-12`);
  for (const ref of collectRefs(schema)) check(ref.startsWith('#/') && resolvePointer(schema, ref) !== undefined, `${name} schema unresolved or external $ref: ${ref}`);
}
pass('schema-parse-ref-integrity', 'strict UTF-8 JSON parse and local $ref resolution');

// Registry is the only DataTypeId value authority.
const ids = registry?.types?.map(type => type.data_type_id) ?? [];
check(ids.length > 0 && new Set(ids).size === ids.length, 'DataTypeId registry values must be non-empty and unique');
const idPattern = new RegExp(registry?.id_pattern ?? 'a^');
ids.forEach(id => check(idPattern.test(id), `DataTypeId does not match registry id_pattern: ${id}`));
for (const type of registry?.types ?? []) {
  check(new Set(type.authority_clauses).size === type.authority_clauses.length, `duplicate authority clause: ${type.data_type_id}`);
  for (const clause of type.authority_clauses) check(dcText.includes(clause), `registry authority clause not found in Data Contract v1.0: ${type.data_type_id} -> ${clause}`);
}
check(dataSchema?.$defs?.dataTypeId?.description?.includes('not a second registry'), 'data schema must disclaim a second DataTypeId registry');
const workflow = await json(workflowSamplePath);
for (const node of workflow?.nodes ?? []) for (const port of node.ports ?? []) check(typeById.has(port.data_type_id), `workflow port DataTypeId is absent from sole registry: ${port.data_type_id}`);
pass('registry-uniqueness-authority', `${ids.length} unique DataTypeId values; workflow references resolve`);

// Explicit semantic anchors prevent registry edits from drifting from approved DC clauses.
const pixel = typeById.get('qivision.data.pixel-point2d');
const metric = typeById.get('qivision.data.metric-point2d');
check(pixel?.coordinate_space === 'pixel' && pixel?.coordinate_unit === 'px' && pixel?.length_unit === 'none', 'PixelPoint2D must remain pixel/px and must not imply metric length');
check(metric?.coordinate_space === 'metric' && metric?.coordinate_unit === 'none' && metric?.length_unit === 'mm', 'MetricPoint2D must remain metric/mm and must not use px');
check(typeById.get('qivision.data.depth-map')?.invalid_value_policy === 'nan-only-depth', 'DepthMap invalid values must be NaN-only');
check(typeById.get('qivision.data.point-cloud')?.invalid_value_policy === 'organized-xyz-nan-unorganized-omit', 'PointCloud invalid policy drifted');
check(typeById.get('qivision.data.transform')?.numeric_precision === 'float64', 'Transform must remain float64 logical precision');
pass('dc-semantic-anchors', 'Pixel/Metric, units, Depth, PointCloud, Transform');

// Vector references, exact rejection reason and mutation sensitivity.
const vectorIds = suite?.vectors?.map(v => v.id) ?? [];
check(new Set(vectorIds).size === vectorIds.length, 'conformance vector IDs must be unique');
for (const key of ['contract_schema','buffer_schema','registry','open_encodings']) check((await json(resolve(here, suite[key]))) !== null, `suite reference is unreadable: ${key}`);
for (const vector of suite?.vectors ?? []) {
  if (!vector.sample) continue;
  const sample = await json(resolve(here, vector.sample));
  if (!sample) continue;
  const actual = validationFailures(sample.subject);
  if (vector.kind === 'accept') {
    check(actual.length === 0, `${vector.id} expected accept, got ${actual.join(',')}`);
    const subjects = sample.subject.object_kind === 'buffer-access-bundle' ? [sample.subject.handle, sample.subject.lease, sample.subject.view] : [sample.subject];
    for (const subject of subjects) {
      const schema = ['buffer-handle','lease','buffer-view'].includes(subject.object_kind) ? bufferSchema : dataSchema;
      const schemaErrors = schemaIssues(subject, schema, schema);
      check(schemaErrors.length === 0, `${vector.id} schema reject: ${schemaErrors.join('; ')}`);
    }
  }
  if (vector.kind === 'reject') {
    check(sample.expected_rule === vector.rule, `${vector.id} sample expected_rule mismatch`);
    check(actual.length === 1 && actual[0] === vector.rule, `${vector.id} expected only ${vector.rule}, got ${actual.join(',') || 'accept'}`);
    const mutated = validationFailures(sample.subject, vector.rule);
    check(mutated.length === 0, `${vector.id} is not target-rule sensitive; disabling ${vector.rule} still rejects with ${mutated.join(',')}`);
  }
}
pass('vectors-and-rule-sensitivity', `${suite?.vectors?.length ?? 0} vectors; each reject flips when its target rule is disabled`);

// Exact structure and profile-scoped numeric equivalence; no platform-wide implicit tolerance.
const structureA = { type_id:'qivision.data.image2d', shape:[2,2], layout:{ pixel_format:'Mono8', stride:2 } };
const structureB = { layout:{ stride:2, pixel_format:'Mono8' }, shape:[2,2], type_id:'qivision.data.image2d' };
const structureC = { layout:{ stride:4, pixel_format:'Mono8' }, shape:[2,2], type_id:'qivision.data.image2d' };
check(canonical(structureA) === canonical(structureB), 'canonical structural comparison must ignore object member order');
check(canonical(structureA) !== canonical(structureC), 'structural equivalence must reject layout differences');
const prohibitedFiles = (await walk(contractDir)).filter(path => path.endsWith('.json'));
for (const path of prohibitedFiles) check(!/global[_ -]?tolerance/i.test(await bytesText(path)), `global tolerance is prohibited in contract candidate: ${relative(root, path)}`);
check(dataSchema?.$defs?.comparisonProfile?.required?.includes('content_hash'), 'ComparisonProfile must be content-bound');
pass('equivalence-boundary', 'exact canonical structure; numeric decisions require versioned content-bound profile');

// Physical encodings remain open; logical schemas must not freeze them.
const openIds = openEncodings?.items?.map(item => item.id) ?? [];
check(openIds.length >= 8 && new Set(openIds).size === openIds.length, 'open encoding registry must be unique and cover Gate A boundaries');
for (const term of ['pointer','shared-memory','transport','ABI']) check(openEncodings?.items?.some(item => JSON.stringify(item).toLowerCase().includes(term.toLowerCase())), `open encodings must record undecided ${term}`);
const schemaText = `${JSON.stringify(dataSchema)} ${JSON.stringify(bufferSchema)}`;
check(!schemaText.includes('sizeof') && !schemaText.includes('uintptr') && !schemaText.includes('HANDLE'), 'logical schemas must not freeze native layout or handle types');
check(dmText.includes('DM-4') && dmText.includes('DM-14'), 'approved DM authority clauses for lease/generation must remain readable');
pass('open-encoding-boundary', `${openIds.length} physical encoding decisions remain explicitly open`);

if (failures.length) {
  console.error(`A-101 DATA CONTRACT VALIDATION: FAIL (${failures.length})`);
  failures.forEach((failure, index) => console.error(`${index + 1}. ${failure}`));
  process.exit(1);
}
console.log(`A-101 DATA CONTRACT VALIDATION: PASS (${checks.length} checks)`);
checks.forEach(item => console.log(`- ${item.name}: ${item.detail}`));
