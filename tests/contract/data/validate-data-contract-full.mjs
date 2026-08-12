import { readFile, readdir } from 'node:fs/promises';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, '../../..');
const contractDir = join(root, 'contracts', 'data');
const dcPath = join(root, 'docs', 'architecture', 'QiVision_Data_Contract_Specification_v1.0.md');
const dmPath = join(root, 'docs', 'architecture', 'QiVision_数据模型与数据管理架构_v0.1.md');
const workflowSamplePath = join(root, 'tests', 'contract', 'workflow', 'samples', 'replay-mock-sink.valid.json');
const fatalUtf8 = new TextDecoder('utf-8', { fatal: true });

const failures = [];
const checks = [];
function check(condition, message) { if (!condition) failures.push(message); }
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
  return pointer.slice(2).split('/').map(value => value.replaceAll('~1', '/').replaceAll('~0', '~'))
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
  if (value && typeof value === 'object') return `{${Object.keys(value).sort().map(key => `${JSON.stringify(key)}:${canonical(value[key])}`).join(',')}}`;
  return JSON.stringify(value);
}
function definedString(value) { return typeof value === 'string' && value.trim().length > 0; }

// Controlled evaluator only: no claim of general JSON Schema implementation.
// The supported set covers every assertion keyword used by the A-101 schemas.
const supportedSchemaKeywords = new Set([
  '$schema', '$id', 'title', 'description', '$defs', '$ref', 'oneOf', 'type', 'const', 'enum',
  'required', 'properties', 'additionalProperties', 'items', 'prefixItems',
  'minLength', 'maxLength', 'pattern', 'minimum', 'maximum', 'minItems', 'maxItems'
]);
function unsupportedSchemaKeywords(schema, path = '$') {
  if (typeof schema === 'boolean') return [];
  if (!schema || typeof schema !== 'object' || Array.isArray(schema)) return [`${path}: schema must be object or boolean`];
  const issues = [];
  for (const [key, value] of Object.entries(schema)) {
    if (!supportedSchemaKeywords.has(key)) issues.push(`${path}: unsupported schema keyword ${key}`);
    if (key === '$defs' || key === 'properties') {
      for (const [childName, child] of Object.entries(value ?? {})) issues.push(...unsupportedSchemaKeywords(child, `${path}.${key}.${childName}`));
    }
    else if (key === 'oneOf' || key === 'prefixItems') {
      (value ?? []).forEach((child, index) => issues.push(...unsupportedSchemaKeywords(child, `${path}.${key}[${index}]`)));
    }
    else if ((key === 'items' || key === 'additionalProperties') && (typeof value === 'boolean' || (value && typeof value === 'object'))) {
      issues.push(...unsupportedSchemaKeywords(value, `${path}.${key}`));
    }
  }
  return issues;
}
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
    schema.type === actualType;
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
const harnessSchema = await json(join(here, 'conformance-subjects.schema.json'));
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
    const header = subject.header ?? {};
    return Number.isInteger(header.event_time_ns) && definedString(header.clock_domain_id) && definedString(header.time_quality) && definedString(header.event_time_semantics);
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
    const scoped = ['qivision.data.pixel-point2d','qivision.data.metric-point2d','qivision.data.pixel-pose2d','qivision.data.metric-pose2d'];
    if (!authority || !scoped.includes(subject.data_type_id)) return true;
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
    return subject.direction === 'T_target_source' && subject.vector_convention === 'column-vector' && subject.translation_mm?.length === 3 && subject.rotation_xyzw?.length === 4 && subject.rotation_xyzw.some(value => value !== 0);
  },
  PROFILE_PREBOUND(subject) {
    if (subject.object_kind !== 'comparison-profile') return true;
    return definedString(subject.profile_id) && definedString(subject.version) && definedString(subject.content_hash);
  },
  NO_GLOBAL_TOLERANCE(subject) {
    return subject.object_kind !== 'comparison-profile' || !Object.hasOwn(subject, 'global_tolerance');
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
    for (let index = 0; index < subject.shape.length; index += 1) last += BigInt(subject.shape[index] - 1) * BigInt(subject.byte_strides[index]);
    return last + element <= offset + length && (subject.planes ?? []).every(plane => BigInt(plane.byte_offset) + BigInt(plane.valid_byte_length) <= offset + length);
  },
  BUFFER_SCOPE_MATCH(subject) {
    if (subject.object_kind !== 'buffer-access-bundle') return true;
    const { handle, lease, view } = subject;
    return handle.handle_id === lease.handle_ref && handle.handle_id === view.handle_ref && lease.lease_id === view.lease_ref &&
      handle.generation_token === lease.generation_token && handle.generation_token === view.generation_token &&
      handle.runtime_epoch === lease.runtime_epoch && handle.runtime_epoch === view.runtime_epoch && lease.state === 'active';
  },
  PUBLISHED_READ_ONLY(subject) {
    return subject.object_kind !== 'buffer-access-bundle' || subject.usage !== 'published-data-object' ||
      (subject.lease?.access_mode === 'read-only' && subject.view?.mapping_access === 'read-only');
  }
};

// These three targets are owned jointly by Schema and semantic validation.
// Disabling one performs a real, narrow Schema mutation before the full rerun.
const schemaMutators = {
  NO_GLOBAL_TOLERANCE(schemas) {
    schemas.data.$defs.comparisonProfile.properties.global_tolerance = { type: 'number', minimum: 0 };
  },
  BUFFER_HANDLE_NOT_AUTHORITY(schemas) {
    schemas.buffer.$defs.bufferHandle.properties.access_authority = { type: 'boolean' };
  },
  BUFFER_VIEW_REQUIRES_LEASE(schemas) {
    schemas.buffer.$defs.bufferView.required = schemas.buffer.$defs.bufferView.required.filter(name => name !== 'lease_ref');
  }
};
function freshSchemas() {
  return { data: structuredClone(dataSchema), buffer: structuredClone(bufferSchema), harness: structuredClone(harnessSchema) };
}
function subjectSchemaIssues(subject, schemas) {
  const issues = [];
  const add = (label, instance, schema) => schemaIssues(instance, schema, schema).forEach(issue => issues.push(`${label}: ${issue}`));
  const dataKinds = new Set(['data-object','data-ref','transform','image-mapping','replay-origin','comparison-profile']);
  const bufferKinds = new Set(['buffer-handle','lease','buffer-view']);
  if (dataKinds.has(subject.object_kind)) add('data-schema', subject, schemas.data);
  else if (bufferKinds.has(subject.object_kind)) add('buffer-schema', subject, schemas.buffer);
  else if (subject.object_kind === 'type-registration-proposal') add('harness-schema', subject, schemas.harness);
  else if (subject.object_kind === 'comparison-assertion') {
    add('harness-schema', subject, schemas.harness);
    add('nested-profile-schema', subject.profile, schemas.data);
  }
  else if (subject.object_kind === 'buffer-access-bundle') {
    add('harness-schema', subject, schemas.harness);
    add('nested-handle-schema', subject.handle, schemas.buffer);
    add('nested-lease-schema', subject.lease, schemas.buffer);
    add('nested-view-schema', subject.view, schemas.buffer);
  }
  else issues.push(`schema-dispatch: unsupported object_kind ${subject.object_kind}`);
  return issues;
}
function schemaOwners(subject, schemas) {
  const owners = [];
  for (const [rule, mutate] of Object.entries(schemaMutators)) {
    const candidate = structuredClone(schemas);
    mutate(candidate);
    if (subjectSchemaIssues(subject, candidate).length === 0) owners.push(rule);
  }
  return owners;
}
function fullValidation(subject, disabledRule = null, applyTargetSchemaMutation = true) {
  const schemas = freshSchemas();
  if (disabledRule && applyTargetSchemaMutation && schemaMutators[disabledRule]) schemaMutators[disabledRule](schemas);
  const schemaErrors = subjectSchemaIssues(subject, schemas);
  const semanticErrors = Object.entries(rules)
    .filter(([name]) => name !== disabledRule)
    .filter(([, validate]) => !validate(subject))
    .map(([name]) => name);
  const roots = new Set(semanticErrors);
  let owners = [];
  if (schemaErrors.length) {
    owners = schemaOwners(subject, schemas).filter(name => name !== disabledRule);
    if (owners.length === 1) roots.add(owners[0]);
    else roots.add(`SCHEMA_VALIDATION[${owners.join('|') || 'unowned'}]`);
  }
  return { roots: [...roots], schemaErrors, semanticErrors, schemaOwners: owners };
}

// Strict JSON/UTF-8, controlled keyword coverage and local reference integrity.
for (const path of (await walk(contractDir)).filter(path => path.endsWith('.json'))) await json(path);
for (const path of (await walk(here)).filter(path => path.endsWith('.json'))) await json(path);
for (const [name, schema] of [['data', dataSchema], ['buffer', bufferSchema], ['harness', harnessSchema]]) {
  check(schema?.$schema === 'https://json-schema.org/draft/2020-12/schema', `${name} schema must declare JSON Schema 2020-12`);
  const unsupported = unsupportedSchemaKeywords(schema);
  check(unsupported.length === 0, `${name} schema exceeds controlled subset: ${unsupported.join('; ')}`);
  for (const ref of collectRefs(schema)) check(ref.startsWith('#/') && resolvePointer(schema, ref) !== undefined, `${name} schema unresolved or external $ref: ${ref}`);
}
pass('controlled-schema-subset', 'local $ref, oneOf, type, const, enum, object/array/string/number bounds; not a general JSON Schema implementation');

// Registry uniqueness and approved semantic anchors.
const ids = registry?.types?.map(type => type.data_type_id) ?? [];
const idPattern = new RegExp(registry?.id_pattern ?? 'a^');
const registryUnique = ids.length > 0 && new Set(ids).size === ids.length && ids.every(id => idPattern.test(id));
check(registryUnique, 'DataTypeId registry values must be non-empty, unique and match id_pattern');
for (const type of registry?.types ?? []) {
  check(new Set(type.authority_clauses).size === type.authority_clauses.length, `duplicate authority clause: ${type.data_type_id}`);
  for (const clause of type.authority_clauses) check(dcText.includes(clause), `registry authority clause not found in Data Contract v1.0: ${type.data_type_id} -> ${clause}`);
}
check(dataSchema?.$defs?.dataTypeId?.description?.includes('not a second registry'), 'data schema must disclaim a second DataTypeId registry');
const workflow = await json(workflowSamplePath);
const workflowTypesResolve = (workflow?.nodes ?? []).flatMap(node => node.ports ?? []).every(port => typeById.has(port.data_type_id));
check(workflowTypesResolve, 'workflow port DataTypeId must resolve in sole registry');
const pixel = typeById.get('qivision.data.pixel-point2d');
const metric = typeById.get('qivision.data.metric-point2d');
check(pixel?.coordinate_space === 'pixel' && pixel?.coordinate_unit === 'px' && pixel?.length_unit === 'none', 'PixelPoint2D must remain pixel/px');
check(metric?.coordinate_space === 'metric' && metric?.coordinate_unit === 'none' && metric?.length_unit === 'mm', 'MetricPoint2D must remain metric/mm');
check(typeById.get('qivision.data.depth-map')?.invalid_value_policy === 'nan-only-depth', 'DepthMap invalid values must be NaN-only');
check(typeById.get('qivision.data.point-cloud')?.invalid_value_policy === 'organized-xyz-nan-unorganized-omit', 'PointCloud invalid policy drifted');
check(typeById.get('qivision.data.transform')?.numeric_precision === 'float64', 'Transform must remain float64 logical precision');
pass('registry-and-dc-anchors', `${ids.length} unique DataTypeId values; workflow references and DC anchors resolve`);

// Every sample-backed vector executes the full Schema + semantic pipeline.
const vectorIds = suite?.vectors?.map(vector => vector.id) ?? [];
check(new Set(vectorIds).size === vectorIds.length, 'conformance vector IDs must be unique');
for (const key of ['contract_schema','buffer_schema','harness_schema','registry','open_encodings']) check((await json(resolve(here, suite[key]))) !== null, `suite reference is unreadable: ${key}`);
const sampleVectors = (suite?.vectors ?? []).filter(vector => vector.sample);
const acceptVectors = sampleVectors.filter(vector => vector.kind === 'accept');
const rejectVectors = sampleVectors.filter(vector => vector.kind === 'reject');
let mutationAcceptCount = 0;
let schemaOwnedRejectCount = 0;
let semanticOnlyRejectCount = 0;
const rejectDetails = [];
check(suite?.repair_record?.finding_id === 'RV-A101-P1-01' && suite?.repair_record?.review_round === 1, 'repair must retain RV-A101-P1-01 and first-round count');
check(suite?.repair_record?.before?.schema_rejected_but_unaccounted === 13 && suite?.repair_record?.before?.meta_mixed_into_mutation_total === 4, 'repair baseline classification must remain explicit');
for (const vector of sampleVectors) {
  const sample = await json(resolve(here, vector.sample));
  if (!sample) continue;
  const original = fullValidation(sample.subject);
  if (vector.kind === 'accept') {
    check(original.roots.length === 0 && original.schemaErrors.length === 0, `${vector.id} expected full accept, got roots=${original.roots.join(',')} schema=${original.schemaErrors.join('; ')}`);
  }
  if (vector.kind === 'reject') {
    check(sample.expected_rule === vector.rule, `${vector.id} sample expected_rule mismatch`);
    check(original.roots.length === 1 && original.roots[0] === vector.rule, `${vector.id} expected only root ${vector.rule}, got ${original.roots.join(',') || 'accept'}`);
    const schemaOwned = Object.hasOwn(schemaMutators, vector.rule);
    if (schemaOwned) {
      schemaOwnedRejectCount += 1;
      check(original.schemaErrors.length > 0 && original.schemaOwners.length === 1 && original.schemaOwners[0] === vector.rule, `${vector.id} must be rejected by the target-owned Schema assertion only`);
      const semanticOnlyDisabled = fullValidation(sample.subject, vector.rule, false);
      check(semanticOnlyDisabled.schemaErrors.length > 0 && semanticOnlyDisabled.roots.length > 0, `${vector.id} must not accept when only the custom rule is disabled; a real Schema mutation is required`);
    }
    else {
      semanticOnlyRejectCount += 1;
      check(original.schemaErrors.length === 0, `${vector.id} semantic target must be Schema-valid before mutation: ${original.schemaErrors.join('; ')}`);
    }
    const mutated = fullValidation(sample.subject, vector.rule);
    const mutationAccepts = mutated.roots.length === 0 && mutated.schemaErrors.length === 0;
    if (mutationAccepts) mutationAcceptCount += 1;
    check(mutationAccepts, `${vector.id} disabling ${vector.rule} must rerun full validation and accept; roots=${mutated.roots.join(',')} schema=${mutated.schemaErrors.join('; ')}`);
    rejectDetails.push(`${vector.id}:${vector.rule}:${schemaOwned ? 'schema-mutation' : 'semantic-mutation'}->accept`);
  }
}
check(acceptVectors.length === 7 && rejectVectors.length === 16, `sample vector classification drifted: accept=${acceptVectors.length}, reject=${rejectVectors.length}`);
check(schemaOwnedRejectCount === 3 && semanticOnlyRejectCount === 13, `reject ownership drifted: schema=${schemaOwnedRejectCount}, semantic=${semanticOnlyRejectCount}`);
check(mutationAcceptCount === rejectVectors.length, `mutation sensitivity incomplete: ${mutationAcceptCount}/${rejectVectors.length}`);
const afterExpected = suite?.repair_record?.after_expected ?? {};
check(afterExpected.sample_accept === acceptVectors.length && afterExpected.sample_reject === rejectVectors.length &&
  afterExpected.semantic_only_reject === semanticOnlyRejectCount && afterExpected.schema_mutation_reject === schemaOwnedRejectCount &&
  afterExpected.mutation_accept === mutationAcceptCount, 'repair after_expected classification does not match executed results');
pass('sample-full-validation', `${sampleVectors.length} sample-backed vectors = ${acceptVectors.length} accept + ${rejectVectors.length} reject; mutations ${mutationAcceptCount}/${rejectVectors.length} accept; reject ownership ${semanticOnlyRejectCount} semantic-only + ${schemaOwnedRejectCount} real Schema mutations`);
pass('reject-mutation-details', rejectDetails.join(', '));

// Meta vectors are executed and reported separately, never in the mutation denominator.
const structureA = { type_id:'qivision.data.image2d', shape:[2,2], layout:{ pixel_format:'Mono8', stride:2 } };
const structureB = { layout:{ stride:2, pixel_format:'Mono8' }, shape:[2,2], type_id:'qivision.data.image2d' };
const structureC = { layout:{ stride:4, pixel_format:'Mono8' }, shape:[2,2], type_id:'qivision.data.image2d' };
const structuralStrict = canonical(structureA) === canonical(structureB) && canonical(structureA) !== canonical(structureC);
const prohibitedFiles = (await walk(contractDir)).filter(path => path.endsWith('.json'));
let noContractGlobalTolerance = true;
for (const path of prohibitedFiles) if (/global[_ -]?tolerance/i.test(await bytesText(path))) noContractGlobalTolerance = false;
const numericProfileOnly = noContractGlobalTolerance && dataSchema?.$defs?.comparisonProfile?.required?.includes('content_hash');
const openIds = openEncodings?.items?.map(item => item.id) ?? [];
const requiredOpenTerms = ['pointer','shared-memory','transport','ABI'];
const openBoundary = openIds.length >= 8 && new Set(openIds).size === openIds.length &&
  requiredOpenTerms.every(term => openEncodings?.items?.some(item => JSON.stringify(item).toLowerCase().includes(term.toLowerCase())));
const schemaText = `${JSON.stringify(dataSchema)} ${JSON.stringify(bufferSchema)}`;
check(!schemaText.includes('sizeof') && !schemaText.includes('uintptr') && !schemaText.includes('HANDLE'), 'logical schemas must not freeze native layout or handle types');
check(dmText.includes('DM-4') && dmText.includes('DM-14'), 'approved DM authority clauses for lease/generation must remain readable');
const metaResults = new Map([
  ['REGISTRY_UNIQUE', registryUnique && workflowTypesResolve],
  ['STRUCTURAL_EQUIVALENCE_STRICT', structuralStrict],
  ['NUMERIC_PROFILE_ONLY', numericProfileOnly],
  ['OPEN_ENCODING_BOUNDARY', openBoundary]
]);
const metaVectors = (suite?.vectors ?? []).filter(vector => vector.kind === 'meta');
check(metaVectors.length === 4, `meta vector classification drifted: ${metaVectors.length}`);
check(suite?.repair_record?.after_expected?.meta_checks === metaVectors.length, 'repair meta-check classification does not match executed results');
for (const vector of metaVectors) {
  check(!vector.sample && vector.execution === 'meta-check' && vector.check_id === vector.rule, `${vector.id} must be an explicit sample-free meta-check`);
  check(metaResults.has(vector.check_id) && metaResults.get(vector.check_id) === true, `${vector.id} meta-check failed or is not executable: ${vector.check_id}`);
}
pass('meta-checks-separated', `${metaVectors.length}/${metaVectors.length} executable meta checks passed; excluded from 16-reject mutation denominator`);
pass('equivalence-and-open-boundary', `strict structure, profile-scoped numeric comparison and ${openIds.length} OPEN physical encodings`);

if (failures.length) {
  console.error(`A-101 DATA CONTRACT VALIDATION: FAIL (${failures.length})`);
  failures.forEach((failure, index) => console.error(`${index + 1}. ${failure}`));
  process.exit(1);
}
console.log(`A-101 DATA CONTRACT VALIDATION: PASS (${checks.length} check groups)`);
checks.forEach(item => console.log(`- ${item.name}: ${item.detail}`));
