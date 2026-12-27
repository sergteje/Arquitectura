// Mixed read/write workload for the audited standalone k6 binary. No external URL or dependencies.
import http from 'k6/http';
import { check, fail, sleep } from 'k6';
import { Counter, Rate } from 'k6/metrics';

const base = 'http://127.0.0.1:8080';
if (__ENV.K6_DISPOSABLE_LAB !== '1' || __ENV.K6_NO_USAGE_REPORT !== 'true' || !['mixed', 'mixed-long'].includes(__ENV.LAB_MODE)) {
  throw new Error('Requires disposable local mixed lab with usage reporting disabled');
}
if (!['100000', '1000000', '10000000'].includes(__ENV.LAB_ROWS)) throw new Error('Unsupported disposable scale');
if (__ENV.LAB_ALLOWED_ORG !== '9007199254740993' || __ENV.LAB_DENIED_ORG !== '9007199254740994') {
  throw new Error('Requires exact disposable organization fixtures');
}
const rows = Number(__ENV.LAB_ROWS);
const long = __ENV.LAB_MODE === 'mixed-long';
if (long && rows !== 1000000) throw new Error('Mixed-long requires exact 1M fixture');
const org = __ENV.LAB_ALLOWED_ORG;
const deniedOrg = __ENV.LAB_DENIED_ORG;
const writerVus = 2;
const writerIterations = long ? 24 : 8;
const casIterations = long ? 12 : 3;
const maxTransient = writerVus + 1; // one own row per writer and one separate CAS contender
const readerVus = 4;
const readDuration = long ? '300s' : '30s';
const timeout = '20s'; // SQL command timeout is 15 s in the disposable host, not a production default.
const json = { 'Content-Type': 'application/json' };
const ok = http.expectedStatuses(200);
const created = http.expectedStatuses(201);
const deleted = http.expectedStatuses(204);
const missing = http.expectedStatuses(404);
const unauthorized = http.expectedStatuses(401);
const compareAndSwap = http.expectedStatuses(200, 409);

const unexpected = new Rate('lab_unexpected_response');
const rateLimited = new Counter('lab_rate_limited');
const unexpected4xx = new Counter('lab_response_4xx_unexpected');
const unexpected5xx = new Counter('lab_response_5xx');
const transportTimeout = new Counter('lab_http_client_timeout');
const transportOther = new Counter('lab_http_transport_other');
const sqlTimeout = new Counter('lab_database_timeout_http');
const sqlDeadlock = new Counter('lab_database_deadlock_http');
const expectedConflicts = new Counter('lab_expected_rowversion_conflicts');
const readerCycles = new Counter('lab_read_cycles_completed');
const transientRead = new Counter('lab_reads_observing_transient_rows');
const writerCycles = new Counter('lab_writer_cycles_completed');
const casCycles = new Counter('lab_cas_cycles_completed');
const cleaned = new Counter('lab_weather_fixtures_cleaned');
const idempotency = new Counter('lab_idempotency_replay_verified');

const endpointNames = [
  'fixture-login', 'fixture-grid-definition', 'anonymous-denied', 'tenant-allowed', 'tenant-denied',
  'weather-page-mixed', 'grid-filtered-mixed', 'mixed-create', 'mixed-fresh-initial', 'mixed-update',
  'mixed-fresh-cleanup', 'mixed-delete', 'mixed-fresh-missing', 'cas-create', 'cas-contender',
  'cas-fresh-cleanup', 'cas-delete', 'cas-fresh-missing', 'lab-idempotency-create',
  'lab-idempotency-submit', 'lab-idempotency-replay', 'lab-idempotency-history', 'lab-idempotency-denied',
];
const perEndpoint = {};
for (const name of endpointNames) {
  perEndpoint['http_req_duration{name:' + name + '}'] = [];
  perEndpoint['http_reqs{name:' + name + '}'] = [];
}
export const options = {
  maxRedirects: 0,
  setupTimeout: '1m',
  // Static endpoint names rather than dynamic row URLs keep cardinality bounded.
  systemTags: ['status', 'method', 'name', 'scenario', 'group', 'check', 'expected_response', 'error_code'],
  scenarios: {
    read: { executor: 'constant-vus', exec: 'readIteration', vus: readerVus, duration: readDuration, gracefulStop: long ? '60s' : '10s' },
    write: { executor: 'per-vu-iterations', exec: 'writeIteration', vus: writerVus,
      iterations: writerIterations, maxDuration: long ? '360s' : '90s', gracefulStop: long ? '60s' : '10s' },
    cas: { executor: 'shared-iterations', exec: 'casIteration', vus: 1,
      iterations: casIterations, maxDuration: long ? '360s' : '90s', gracefulStop: long ? '60s' : '10s' },
    ...(long ? { replay: { executor: 'shared-iterations', exec: 'replayIteration', vus: 1, iterations: 1,
      startTime: '60s', maxDuration: '90s', gracefulStop: '20s' } } : {}),
  },
  summaryTrendStats: ['min','med','p(95)','p(99)','max','count'],
  thresholds: {
    checks: ['rate==1'],
    http_req_failed: ['rate==0'],
    lab_unexpected_response: [{ threshold: 'rate==0', abortOnFail: true, delayAbortEval: '5s' }],
    lab_rate_limited: ['count==0'],
    lab_response_4xx_unexpected: ['count==0'],
    lab_response_5xx: ['count==0'],
    lab_http_client_timeout: ['count==0'],
    lab_http_transport_other: ['count==0'],
    lab_database_timeout_http: ['count==0'],
    lab_database_deadlock_http: ['count==0'],
    lab_expected_rowversion_conflicts: ['count==' + casIterations],
    lab_read_cycles_completed: ['count>0'],
    lab_writer_cycles_completed: ['count==' + writerVus * writerIterations],
    lab_cas_cycles_completed: ['count==' + casIterations],
    lab_weather_fixtures_cleaned: ['count==' + (writerVus * writerIterations + casIterations)],
    lab_idempotency_replay_verified: ['count==1'],
    ...perEndpoint,
  },
};

function params(token, name, callback = ok, extra = {}) {
  const headers = token ? { ...json, Authorization: 'Bearer ' + token, ...extra } : { ...json, ...extra };
  return { headers, tags: { name }, responseCallback: callback, timeout, redirects: 0 };
}
function body(response) {
  try { return response.json(); } catch (_) { return null; }
}
function observe(response, expected, problemCode) {
  const value = body(response);
  const successful = response.status === expected && (problemCode === undefined || value?.code === problemCode);
  rateLimited.add(response.status === 429 ? 1 : 0);
  unexpected.add(!successful && response.status !== 429);
  unexpected4xx.add(response.status >= 400 && response.status < 500 && response.status !== 429 && !successful ? 1 : 0);
  unexpected5xx.add(response.status >= 500 ? 1 : 0);
  transportTimeout.add(response.status === 0 && response.error_code === 1050 ? 1 : 0);
  transportOther.add(response.status === 0 && response.error_code !== 1050 ? 1 : 0);
  sqlTimeout.add(value?.code === 'DATABASE_TIMEOUT' ? 1 : 0);
  sqlDeadlock.add(value?.code === 'DATABASE_DEADLOCK' ? 1 : 0);
  return { successful, value };
}
function requireCheck(condition, label) {
  if (!check(Boolean(condition), { [label]: value => value })) fail(label);
}
const validId = id => Number.isSafeInteger(id) && id > 0;
const validVersion = version => typeof version === 'string' && /^[a-f0-9]{16}$/i.test(version);
const bigintId = value => typeof value === 'string' && /^[1-9][0-9]{0,18}$/.test(value) &&
  (value.length < 19 || value <= '9223372036854775807');

function tenantIsolation(token) {
  const allowed = observe(http.get(base + '/api/organizations/' + org + '/context', params(token, 'tenant-allowed')), 200);
  const denied = observe(http.get(base + '/api/organizations/' + deniedOrg + '/context', params(token, 'tenant-denied', missing)), 404, 'ORGANIZATION_NOT_FOUND');
  requireCheck(allowed.successful && allowed.value?.organizationId === org, 'allowed context is exact organization');
  requireCheck(denied.successful && denied.value?.organizationId === undefined, 'unrelated organization denied without context');
}

function verifyIdempotency(token) {
  // Exactly one synthetic request in the dedicated organization; workflow SQL validates and cleans it.
  const path = base + '/api/organizations/' + org + '/lab-requests';
  const subject = 'k6-mixed-idempotency';
  const creation = observe(http.post(path, JSON.stringify({ subject, notes: null, lines: ['Synthetic receipt fixture'] }),
    params(token, 'lab-idempotency-create', created)), 201);
  const request = creation.value;
  requireCheck(creation.successful && request?.organizationId === org && bigintId(request?.requestId)
    && request.subject === subject && request.state === 'draft' && validVersion(request.version),
    'idempotency fixture created in exact organization');
  const route = path + '/' + request.requestId;
  const denied = observe(http.get(base + '/api/organizations/' + deniedOrg + '/lab-requests/' + request.requestId,
    params(token, 'lab-idempotency-denied', missing)), 404, 'ORGANIZATION_NOT_FOUND');
  requireCheck(denied.successful && denied.value?.subject === undefined && denied.value?.requestId === undefined,
    'foreign direct request read denied without projection');
  const key = 'k6-mixed-idempotency-v1';
  const payload = JSON.stringify({ version: request.version });
  const first = http.post(route + '/submit', payload, params(token, 'lab-idempotency-submit', ok, { 'Idempotency-Key': key }));
  const committed = observe(first, 200);
  requireCheck(committed.successful && committed.value?.organizationId === org
    && committed.value?.requestId === request.requestId && committed.value?.state === 'submitted'
    && validVersion(committed.value.version) && committed.value.version !== request.version,
    'submit committed once with new version');
  // Explicit documented same-key replay, never a retry after an uncertain generic failure.
  const again = http.post(route + '/submit', payload, params(token, 'lab-idempotency-replay', ok, { 'Idempotency-Key': key }));
  const replay = observe(again, 200);
  requireCheck(replay.successful && again.body === first.body, 'same key and original version return exact receipt');
  const history = observe(http.get(route + '/history?page=1&pageSize=20', params(token, 'lab-idempotency-history')), 200);
  requireCheck(history.successful && history.value?.totalCount === 2 && Array.isArray(history.value.items)
    && history.value.items.filter(item => item.action === 'submitted').length === 1,
    'same receipt creates one submitted history event');
  idempotency.add(1);
}

export function setup() {
  const login = observe(http.post(base + '/api/auth/login', JSON.stringify({
    email: __ENV.LAB_EMAIL, password: __ENV.LAB_PASSWORD,
  }), params(null, 'fixture-login')), 200);
  requireCheck(login.successful && typeof login.value?.accessToken === 'string', 'disposable login succeeds');
  const token = login.value.accessToken;
  const definition = observe(http.get(base + '/api/datatable/WeatherForecasts/definition', params(token, 'fixture-grid-definition')), 200);
  requireCheck(definition.successful, 'Weather grid metadata exists');
  const anonymous = observe(http.get(base + '/api/weatherforecast/?page=1&pageSize=20', params(null, 'anonymous-denied', unauthorized)), 401);
  requireCheck(anonymous.successful, 'anonymous read denied');
  tenantIsolation(token);
  if (!long) verifyIdempotency(token);
  return { token, date: new Date(Date.now() + 86400000).toISOString().slice(0,10) };
}

export function replayIteration({ token }) { verifyIdempotency(token); }

function checkReadPage(result, page, min, max, rowCheck, label) {
  const value = result.value;
  requireCheck(result.successful && value?.page === page && value?.pageSize === 20
    && Number.isSafeInteger(value.totalCount) && value.totalCount >= min && value.totalCount <= max
    && Array.isArray(value.items) && value.items.length === 20 && rowCheck(value.items), label);
}
function uniqueRows(items, id) {
  return items.every(item => validId(id(item))) && new Set(items.map(id)).size === items.length;
}
export function readIteration({ token }) {
  const page = (__ITER % 5) + 1;
  const weather = observe(http.get(base + '/api/weatherforecast/?page=' + page + '&pageSize=20',
    params(token, 'weather-page-mixed')), 200);
  checkReadPage(weather,page,rows,rows+maxTransient,items => uniqueRows(items,item=>item.id)
    && items.every(item=>validVersion(item.version)&&Number.isInteger(item.temperatureC)),
    'Weather mixed page within bounded transient row count');
  transientRead.add(weather.value.totalCount > rows ? 1 : 0);
  const grid = observe(http.post(base + '/api/datatable/WeatherForecasts/data',
    JSON.stringify({ page, pageSize: 20, sorting: [{ id: 'Id', desc: false }],
      filters: [{ id: 'TemperatureC', operator: 'equals', value: 0 }] }),
    params(token, 'grid-filtered-mixed')), 200);
  checkReadPage(grid,page,rows/25,rows/25,items => uniqueRows(items,item=>item.Id)
    && items.every((item,i)=>item.TemperatureC===0&&(i===0||items[i-1].Id<item.Id)),
    'filtered ordered seed page and exact denominator unchanged by negative transient writes');
  if (__ITER % 5 === 0) tenantIsolation(token);
  readerCycles.add(1);
  sleep(0.35);
}

function marker(kind) { return 'k6-mixed-' + kind + '-' + __VU + '-' + __ITER; }
function createFixture(token, date, summary, name) {
  const desired = { date, temperatureC: -20, summary };
  const creation = observe(http.post(base + '/api/weatherforecast',JSON.stringify(desired),params(token,name,created)),201);
  const value = creation.value;
  // Retain a verified own identity for finally cleanup even if another response field is invalid.
  const fixture = validId(value?.id) && value.summary === summary ? value : null;
  return { desired, fixture, valid: creation.successful && fixture !== null && validVersion(fixture.version)
    && fixture.temperatureC === desired.temperatureC };
}
function sameForecast(actual, expected) {
  return actual?.id === expected.id && actual?.summary === expected.summary
    && actual?.version === expected.version && actual?.temperatureC === expected.temperatureC;
}
function fresh(token, id, name) {
  return observe(http.get(base + '/api/weatherforecast/' + id + '?fresh=true',params(token,name)),200);
}
function cleanup(token, fixture, expected, kind) {
  if (!fixture) return; // unidentified failed creation must fail the SQL post-run invariant; never guess an ID.
  const latest = fresh(token,fixture.id,kind+'-fresh-cleanup');
  requireCheck(latest.successful && latest.value?.id === fixture.id && latest.value?.summary === fixture.summary
    && validVersion(latest.value.version), 'cleanup fresh read proves ownership and version');
  // Preserve evidence of a wrong winner/receipt but still remove this verified synthetic row once.
  const matches = !expected || sameForecast(latest.value,expected);
  const result = observe(http.del(base + '/api/weatherforecast/' + fixture.id + '?expectedVersion=' + latest.value.version,
    null,params(token,kind+'-delete',deleted)),204);
  requireCheck(result.successful,'disposable Weather row removed using observed version');
  const absent = observe(http.get(base + '/api/weatherforecast/' + fixture.id + '?fresh=true',
    params(token,kind+'-fresh-missing',missing)),404,'WEATHERFORECAST_NOT_FOUND');
  requireCheck(absent.successful,'deleted Weather row absent on fresh read');
  cleaned.add(1);
  requireCheck(matches,'fresh read reflects exact successful write');
}

export function writeIteration({ token,date }) {
  let fixture = null, expected = null;
  const summary = marker('write');
  try {
    const creation=createFixture(token,date,summary,'mixed-create');
    fixture=creation.fixture;
    requireCheck(creation.valid,'writer creates own fixture with version');
    const before=fresh(token,fixture.id,'mixed-fresh-initial');
    requireCheck(before.successful&&sameForecast(before.value,fixture),'fresh read confirms writer creation');
    const update=observe(http.put(base+'/api/weatherforecast/'+fixture.id,
      JSON.stringify({...creation.desired,temperatureC:-19,expectedVersion:fixture.version}),
      params(token,'mixed-update')),200);
    requireCheck(update.successful&&update.value?.id===fixture.id&&update.value?.summary===summary
      &&update.value?.temperatureC===-19&&validVersion(update.value.version)&&update.value.version!==fixture.version,
      'writer CAS succeeds with new version');
    expected=update.value;
  } finally { cleanup(token,fixture,expected,'mixed'); }
  writerCycles.add(1);
  sleep(long ? 10 : 1);
}

export function casIteration({ token,date }) {
  let fixture = null, expected = null;
  const summary = marker('cas');
  try {
    const creation=createFixture(token,date,summary,'cas-create');
    fixture=creation.fixture;
    requireCheck(creation.valid,'CAS own fixture created with version');
    const url=base+'/api/weatherforecast/'+fixture.id;
    const responses=http.batch([
      ['PUT',url,JSON.stringify({...creation.desired,temperatureC:-18,expectedVersion:fixture.version}),params(token,'cas-contender',compareAndSwap)],
      ['PUT',url,JSON.stringify({...creation.desired,temperatureC:-17,expectedVersion:fixture.version}),params(token,'cas-contender',compareAndSwap)],
    ]);
    const results=responses.map(response=>observe(response,response.status===409?409:200,response.status===409?'WEATHERFORECAST_CONFLICT':undefined));
    const winner=responses.findIndex(response=>response.status===200);
    const loser=responses.findIndex(response=>response.status===409);
    requireCheck(winner>=0&&loser>=0&&results.every(result=>result.successful),'CAS exactly one 200 and one classified rowversion 409');
    expectedConflicts.add(1);
    const winning=results[winner].value;
    requireCheck(winning?.id===fixture.id&&winning?.summary===summary&&winning?.temperatureC===(winner===0?-18:-17)
      &&validVersion(winning.version)&&winning.version!==fixture.version,'CAS winner is exact contender and new version');
    expected=winning;
  } finally { cleanup(token,fixture,expected,'cas'); }
  casCycles.add(1);
  sleep(long ? 20 : 2);
}

export function handleSummary(data) {
  // Never publish setup_data (token), raw request/response, dynamic URLs or headers.
  return { ['k6-' + __ENV.LAB_MODE + '.json']: JSON.stringify({
    fixtureRows:rows, sqlCommandTimeoutSeconds:15, httpDeadlineSeconds:20,
    workload:{readerVus,readDuration,writerVus,writerIterations,casIterations,maxTransient},
    root_group:data.root_group, metrics:data.metrics, durationMs:data.state?.testRunDurationMs,
  },null,2) };
}
