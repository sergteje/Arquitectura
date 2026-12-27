// Standalone k6 OSS script. The CI fixture is intentionally not configurable to a remote host.
import http from 'k6/http';
import { check, sleep, fail } from 'k6';
import { Counter, Rate } from 'k6/metrics';

const base = 'http://127.0.0.1:8080';
if (__ENV.K6_DISPOSABLE_LAB !== '1' || __ENV.K6_NO_USAGE_REPORT !== 'true') {
  throw new Error('Requires disposable local lab and disabled usage reporting');
}
const totalRows = Number(__ENV.LAB_ROWS || '100000');
if (!['100000','1000000','10000000'].includes(__ENV.LAB_ROWS || '100000')) throw new Error('Invalid bounded fixture rows');
const smoke = __ENV.LAB_MODE === 'smoke';
if (!smoke && __ENV.LAB_MODE !== 'load') throw new Error('LAB_MODE must be smoke or load');

const rateLimited = new Counter('lab_rate_limited');
const unexpected = new Rate('lab_unexpected_response');
const response4xx = new Counter('lab_response_4xx_unexpected');
const response5xx = new Counter('lab_response_5xx');
const expectedConflicts = new Counter('lab_expected_rowversion_conflicts');
const clientTimeout = new Counter('lab_client_timeouts');
const transport = new Counter('lab_transport_errors');
const sqlTimeout = new Counter('lab_sql_timeout_response');
const sqlDeadlock = new Counter('lab_sql_deadlock_response');
const ok = http.expectedStatuses(200);
const unauthorized = http.expectedStatuses(401);
const notFound = http.expectedStatuses(404);
const created = http.expectedStatuses(201);
const empty = http.expectedStatuses(204);
const compareAndSwap = http.expectedStatuses(200, 409);
const json = { 'Content-Type': 'application/json' };

export const options = {
  maxRedirects: 0,
  scenarios: smoke
    ? { smoke: { executor: 'shared-iterations', vus: 1, iterations: 3, maxDuration: totalRows === 100000 ? '30s' : '3m' } }
    : { read: { executor: 'ramping-vus', startVUs: 1, stages: [
      { duration: '15s', target: 2 },
      { duration: '20s', target: 5 },
      { duration: '20s', target: 10 },
      { duration: '15s', target: 0 },
    ], gracefulRampDown: '5s', gracefulStop: '5s' } },
  summaryTrendStats: ['min','med','p(95)','p(99)','max','count'],
  // These are correctness limits, not performance SLOs. First collect a measured baseline.
  thresholds: {
    checks: ['rate==1'],
    lab_unexpected_response: [{ threshold: 'rate==0', abortOnFail: true, delayAbortEval: '5s' }],
    lab_rate_limited: ['count==0'],
    'http_req_duration{name:weather-page}': [],
    'http_req_duration{name:grid-sorted}': [],
    'http_req_duration{name:grid-filtered}': [],
    'http_reqs{name:weather-page}': [],
    'http_reqs{name:grid-sorted}': [],
    'http_reqs{name:grid-filtered}': [],
  },
};

function params(token, name, responseCallback = ok) {
  return { headers: token ? { ...json, Authorization: 'Bearer ' + token } : json,
    tags: { name }, responseCallback, redirects: 0, timeout: '20s' };
}
function record(response, expected) {
  const code = response.status !== expected && response.status !== 429 ? body(response)?.code : null;
  clientTimeout.add(response.status === 0 && response.error_code === 1050 ? 1 : 0);
  transport.add(response.status === 0 ? 1 : 0);
  sqlTimeout.add(code === 'DATABASE_TIMEOUT' ? 1 : 0);
  sqlDeadlock.add(code === 'DATABASE_DEADLOCK' ? 1 : 0);
  rateLimited.add(response.status === 429 ? 1 : 0);
  unexpected.add(response.status !== expected && response.status !== 429);
  response4xx.add(response.status >= 400 && response.status < 500 && response.status !== expected && response.status !== 429 ? 1 : 0);
  response5xx.add(response.status >= 500 ? 1 : 0);
  return response.status === expected;
}
function body(response) {
  try { return response.json(); } catch (_) { return null; }
}

export function setup() {
  const login = http.post(base + '/api/auth/login', JSON.stringify({
    email: __ENV.LAB_EMAIL, password: __ENV.LAB_PASSWORD,
  }), params(null, 'fixture-login'));
  const session = body(login);
  if (!check(login, { 'fixture login succeeds': r => record(r, 200) && typeof session?.accessToken === 'string' }))
    fail('Disposable fixture login failed');
  const token = session.accessToken;
  // The SQL DACPAC does not include grid metadata seed; preflight verifies the real setup.
  const definition = http.get(base + '/api/datatable/WeatherForecasts/definition', params(token, 'grid-definition'));
  if (!check(definition, { 'Weather grid metadata is available': r => record(r, 200) }))
    fail('Disposable Weather grid definition missing; run the existing metadata seed');
  if (smoke) {
    const unauth = http.get(base + '/api/weatherforecast/?page=1&pageSize=20', params(null, 'auth-negative', unauthorized));
    if (!check(unauth, { 'anonymous request denied': r => record(r, 401) })) fail('Anonymous read unexpectedly allowed');
    const allowed = http.get(base + '/api/organizations/' + __ENV.LAB_ALLOWED_ORG + '/context', params(token, 'tenant-allowed'));
    const denied = http.get(base + '/api/organizations/' + __ENV.LAB_DENIED_ORG + '/context', params(token, 'tenant-denied', notFound));
    check(allowed, { 'member can read tenant context': r => record(r, 200) });
    check(denied, { 'existing unrelated tenant denied': r => record(r, 404) });
    verifyRowversion(token);
  }
  return { token };
}

function verifyRowversion(token) {
  // Creation rejects past dates; use tomorrow in UTC so this disposable fixture remains valid.
  const date = new Date(Date.now() + 86400000).toISOString().slice(0, 10);
  const values = { date, temperatureC: 20, summary: 'Disposable CAS fixture' };
  const creation = http.post(base + '/api/weatherforecast', JSON.stringify(values), params(token, 'fixture-create', created));
  const fixture = body(creation);
  const validVersion = value => typeof value === 'string' && /^[a-f0-9]{16}$/i.test(value);
  if (!check(creation, { 'CAS fixture created': r => record(r, 201) && Number.isSafeInteger(fixture?.id) && validVersion(fixture?.version) }))
    fail('Could not create disposable rowversion fixture (HTTP ' + creation.status + ')');
  const url = base + '/api/weatherforecast/' + fixture.id;
  const [first, second] = http.batch([
    ['PUT', url, JSON.stringify({ ...values, temperatureC: 21, expectedVersion: fixture.version }), params(token, 'cas-contender', compareAndSwap)],
    ['PUT', url, JSON.stringify({ ...values, temperatureC: 22, expectedVersion: fixture.version }), params(token, 'cas-contender', compareAndSwap)],
  ]);
  for (const response of [first, second]) {
    record(response, response.status === 409 ? 409 : 200);
    expectedConflicts.add(response.status === 409 ? 1 : 0);
  }
  if (!check([first, second], { 'CAS contenders yield exactly one success and one conflict': responses =>
    responses.filter(r => r.status === 200).length === 1 && responses.filter(r => r.status === 409).length === 1 }))
    fail('Unexpected rowversion conflict result');
  const conflict = body(first.status === 409 ? first : second);
  if (!check(conflict, { 'losing write has the rowversion conflict code': r => r?.code === 'WEATHERFORECAST_CONFLICT' }))
    fail('Unexpected conflict problem');
  const winning = body(first.status === 200 ? first : second);
  if (!check(winning, { 'winning write has different rowversion': r => r?.id === fixture.id && validVersion(r?.version) && r.version !== fixture.version }))
    fail('Invalid winning rowversion');
  const latest = http.get(url + '?fresh=true', params(token, 'cas-fresh'));
  if (!check(latest, { 'fresh read reflects winner': r => record(r, 200) && body(r)?.version === winning.version && body(r)?.temperatureC === winning.temperatureC }))
    fail('Fresh read did not return the winner');
  const deletion = http.del(url + '?expectedVersion=' + winning.version, null, params(token, 'fixture-delete', empty));
  if (!check(deletion, { 'CAS fixture removed': r => record(r, 204) })) fail('Could not clean CAS fixture');
}

function checkPage(response, page, total, name, rowCheck) {
  const value = body(response);
  const successful = record(response, 200);
  check(response, {
    [name + ' HTTP status ' + response.status + ' (expect 200)']: () => successful,
    [name + ' returns requested page and valid rows']: () => successful &&
      value?.page === page && value?.pageSize === 20 && value?.totalCount === total &&
      Array.isArray(value.items) && value.items.length === 20 && rowCheck(value.items),
  });
}

function temperature(row) { return row.TemperatureC ?? row.temperatureC; }
function rowId(row) { return row.Id ?? row.id; }
const uniqueIds = rows => rows.every(r => Number.isSafeInteger(rowId(r)) && rowId(r) > 0) &&
  new Set(rows.map(rowId)).size === rows.length;

export default function ({ token }) {
  const page = (__ITER % 5) + 1;
  checkPage(http.get(base + '/api/weatherforecast/?page=' + page + '&pageSize=20',
    params(token, 'weather-page')), page, totalRows, 'Weather', uniqueIds);
  checkPage(http.post(base + '/api/datatable/WeatherForecasts/data',
    JSON.stringify({ page, pageSize: 20, sorting: [{ id: 'TemperatureC', desc: false }] }),
    params(token, 'grid-sorted')), page, totalRows, 'Grid sort',
    rows => uniqueIds(rows) && rows.every((r,i) => Number.isInteger(temperature(r)) &&
      (i === 0 || temperature(rows[i-1]) <= temperature(r))));
  checkPage(http.post(base + '/api/datatable/WeatherForecasts/data',
    JSON.stringify({ page, pageSize: 20, sorting: [{ id: 'Id', desc: false }],
      filters: [{ id: 'TemperatureC', operator: 'equals', value: 0 }] }),
    params(token, 'grid-filtered')), page, totalRows/25, 'Grid filter',
    rows => uniqueIds(rows) && rows.every((r,i) => temperature(r) === 0 &&
      (i === 0 || rowId(rows[i-1]) < rowId(r))));
  if (!smoke) sleep(0.5);
}

export function handleSummary(data) {
  // k6 includes setup_data (our short-lived synthetic JWT) in the raw object.
  // Explicit allowlist prevents publishing setup_data, response bodies, or session material.
  const safe = { root_group: data.root_group, metrics: data.metrics,
    durationMs: data.state?.testRunDurationMs };
  return { [smoke ? 'k6-smoke.json' : 'k6-load.json']: JSON.stringify(safe, null, 2) };
}
