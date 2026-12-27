// Standalone k6 OSS script. The CI fixture is intentionally not configurable to a remote host.
import http from 'k6/http';
import { check, sleep, fail } from 'k6';
import { Counter, Rate } from 'k6/metrics';

const base = 'http://127.0.0.1:8080';
if (__ENV.K6_DISPOSABLE_LAB !== '1' || __ENV.K6_NO_USAGE_REPORT !== 'true') {
  throw new Error('Requires disposable local lab and disabled usage reporting');
}
const smoke = __ENV.LAB_MODE === 'smoke';
if (!smoke && __ENV.LAB_MODE !== 'load') throw new Error('LAB_MODE must be smoke or load');

const rateLimited = new Counter('lab_rate_limited');
const unexpected = new Rate('lab_unexpected_response');
const ok = http.expectedStatuses(200);
const unauthorized = http.expectedStatuses(401);
const notFound = http.expectedStatuses(404);
const json = { 'Content-Type': 'application/json' };

export const options = {
  maxRedirects: 0,
  scenarios: smoke
    ? { smoke: { executor: 'shared-iterations', vus: 1, iterations: 3, maxDuration: '30s' } }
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
    tags: { name }, responseCallback, redirects: 0, timeout: '10s' };
}
function record(response, expected) {
  rateLimited.add(response.status === 429 ? 1 : 0);
  unexpected.add(response.status !== expected && response.status !== 429);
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
  if (smoke) {
    const unauth = http.get(base + '/api/weatherforecast/?page=1&pageSize=20', params(null, 'auth-negative', unauthorized));
    if (!check(unauth, { 'anonymous request denied': r => record(r, 401) })) fail('Anonymous read unexpectedly allowed');
    const allowed = http.get(base + '/api/organizations/' + __ENV.LAB_ALLOWED_ORG + '/context', params(token, 'tenant-allowed'));
    const denied = http.get(base + '/api/organizations/' + __ENV.LAB_DENIED_ORG + '/context', params(token, 'tenant-denied', notFound));
    check(allowed, { 'member can read tenant context': r => record(r, 200) });
    check(denied, { 'existing unrelated tenant denied': r => record(r, 404) });
  }
  return { token };
}

function checkPage(response, page, total, name, rowCheck) {
  const value = body(response);
  const successful = record(response, 200);
  check(response, {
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
    params(token, 'weather-page')), page, 100000, 'Weather', uniqueIds);
  checkPage(http.post(base + '/api/datatable/WeatherForecasts/data',
    JSON.stringify({ page, pageSize: 20, sorting: [{ id: 'TemperatureC', desc: false }] }),
    params(token, 'grid-sorted')), page, 100000, 'Grid sort',
    rows => uniqueIds(rows) && rows.every((r,i) => Number.isInteger(temperature(r)) &&
      (i === 0 || temperature(rows[i-1]) <= temperature(r))));
  checkPage(http.post(base + '/api/datatable/WeatherForecasts/data',
    JSON.stringify({ page, pageSize: 20, sorting: [{ id: 'Id', desc: false }],
      filters: [{ id: 'TemperatureC', operator: 'equals', value: 0 }] }),
    params(token, 'grid-filtered')), page, 4000, 'Grid filter',
    rows => uniqueIds(rows) && rows.every((r,i) => temperature(r) === 0 &&
      (i === 0 || rowId(rows[i-1]) < rowId(r))));
  if (!smoke) sleep(0.5);
}

export function handleSummary(data) {
  // Summary is aggregate metrics only; no request/response data or session material.
  return { [smoke ? 'k6-smoke.json' : 'k6-load.json']: JSON.stringify(data, null, 2) };
}
