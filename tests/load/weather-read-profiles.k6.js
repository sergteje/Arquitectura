// Disposable CI-only HTTP profiles. No remote URL, body logging, retries or external telemetry.
import http from 'k6/http';
import { check, sleep, fail } from 'k6';
import execution from 'k6/execution';
import { Counter, Rate } from 'k6/metrics';

const base = 'http://127.0.0.1:8080';
if (__ENV.K6_DISPOSABLE_LAB !== '1' || __ENV.K6_NO_USAGE_REPORT !== 'true')
  throw new Error('Requires disposable local lab and disabled usage reporting');
const rows = Number(__ENV.LAB_ROWS);
if (!['100000','1000000','10000000'].includes(__ENV.LAB_ROWS)) throw new Error('Invalid LAB_ROWS');
const mode = __ENV.LAB_MODE;
const stage = __ENV.LAB_STAGE || 'main';
const stepVus = Number(__ENV.LAB_STEP_VUS || '0');
if (!['rampup','load','stress','spike','soak','soak-long','breakpoint','scale'].includes(mode)) throw new Error('Invalid LAB_MODE');
if (mode === 'breakpoint' && ![1,2,5,10,20,40].includes(stepVus)) throw new Error('Invalid bounded stress step');

const rateLimited = new Counter('lab_rate_limited');
const unexpected = new Rate('lab_unexpected_response');
const transport = new Counter('lab_transport_errors');
const clientTimeout = new Counter('lab_client_timeouts');
const status4xx = new Counter('lab_response_4xx_unexpected');
const status5xx = new Counter('lab_response_5xx');
const sqlTimeout = new Counter('lab_sql_timeout_response');
const sqlDeadlock = new Counter('lab_sql_deadlock_response');
const httpOk = new Counter('lab_http_200');
const correctness = new Rate('lab_invalid_payload');
const ok = http.expectedStatuses(200);
const json = {'Content-Type':'application/json'};
const names = ['weather-page','grid-sorted','grid-filtered'];
const scenarios = mode === 'spike' ? {
  warm: {executor:'constant-vus',vus:2,duration:'20s',gracefulStop:'5s'},
  spike: {executor:'constant-vus',vus:20,duration:'20s',startTime:'20s',gracefulStop:'5s'},
  recovery: {executor:'constant-vus',vus:2,duration:'20s',startTime:'40s',gracefulStop:'25s'},
} : mode==='rampup' ? {read:{executor:'ramping-vus',startVUs:1,stages:[{duration:'15s',target:2},{duration:'20s',target:5},{duration:'20s',target:10},{duration:'15s',target:0}],gracefulRampDown:'5s',gracefulStop:'25s'}} : {read: {executor:'constant-vus',
    vus:mode==='load'?5:mode==='stress'?20:mode==='breakpoint'?stepVus:(mode==='soak'||mode==='soak-long')?3:1,
    duration:mode==='load'||mode==='stress'?'60s':mode==='breakpoint'?'30s':mode==='soak'?'180s':mode==='soak-long'?'900s':'30s',
    gracefulStop:'65s'}};
const thresholds = {
  checks: ['rate==1'],
  lab_unexpected_response:[{threshold:'rate==0',abortOnFail:true,delayAbortEval:'5s'}],
  lab_invalid_payload:[{threshold:'rate==0',abortOnFail:true,delayAbortEval:'5s'}],
  lab_rate_limited:[{threshold:'count==0',abortOnFail:mode!=='spike',delayAbortEval:'5s'}],
};
for (const name of names) {
  for (const phase of Object.keys(scenarios)) {
    const tag = '{name:'+name+',scenario:'+phase+'}';
    for (const metric of ['http_req_duration','http_reqs','lab_http_200','lab_client_timeouts','lab_transport_errors',
      'lab_rate_limited','lab_response_4xx_unexpected','lab_response_5xx','lab_sql_timeout_response','lab_sql_deadlock_response','lab_invalid_payload'])
      thresholds[metric+tag]=[];
    if(mode==='rampup') for(const ramp of ['ramp-1-2','ramp-2-5','ramp-5-10','ramp-10-0'])
      for(const metric of ['http_req_duration','http_reqs']) thresholds[metric+'{name:'+name+',phase:'+ramp+'}']=[];
  }
}
export const options = {maxRedirects:0,scenarios,thresholds,
  summaryTrendStats:['min','med','p(95)','p(99)','max','count']};

function phaseTag() {
  if(mode!=='rampup') return undefined;
  const elapsed=Date.now()-execution.scenario.startTime;
  return elapsed<15000?'ramp-1-2':elapsed<35000?'ramp-2-5':elapsed<55000?'ramp-5-10':'ramp-10-0';
}
function params(token, name) {
  return {headers:token?{...json,Authorization:'Bearer '+token}:json,tags:names.includes(name)&&mode==='rampup'?{name,phase:phaseTag()}:{name},responseCallback:ok,redirects:0,
    // Server SqlClient command timeout is 15s; observe its error response before our own client deadline.
    timeout:'20s'};
}
function body(response) {try{return response.json();}catch(_){return null;}}
function record(response,name) {
  const tags=names.includes(name)&&mode==='rampup'?{name,phase:phaseTag()}:{name}, status=response.status, code=(status!==200&&status!==429)?body(response)?.code:null;
  // k6 error_code=1050 identifies HTTP request timeout; other transport failures are separate.
  const failed=status===0;
  rateLimited.add(status===429?1:0,tags);
  unexpected.add(status!==200&&status!==429,tags);
  transport.add(failed?1:0,tags);
  clientTimeout.add(failed&&response.error_code===1050?1:0,tags);
  status4xx.add(status>=400&&status<500&&status!==429?1:0,tags);
  status5xx.add(status>=500?1:0,tags);
  sqlTimeout.add(code==='DATABASE_TIMEOUT'?1:0,tags);
  sqlDeadlock.add(code==='DATABASE_DEADLOCK'?1:0,tags);
  httpOk.add(status===200?1:0,tags);
  return status===200;
}
export function setup() {
  const response=http.post(base+'/api/auth/login',JSON.stringify({email:__ENV.LAB_EMAIL,password:__ENV.LAB_PASSWORD}),params(null,'fixture-login'));
  const session=body(response);
  if (!check(response,{'fixture login succeeds':r=>record(r,'fixture-login')&&typeof session?.accessToken==='string'}))
    fail('Disposable fixture login failed');
  const definition=http.get(base+'/api/datatable/WeatherForecasts/definition',params(session.accessToken,'grid-definition'));
  if (!check(definition,{'grid definition available':r=>record(r,'grid-definition')})) fail('Grid metadata unavailable');
  return {token:session.accessToken};
}
const rowId=r=>r.Id??r.id,temperature=r=>r.TemperatureC??r.temperatureC;
const uniqueIds=items=>items.every(r=>Number.isSafeInteger(rowId(r))&&rowId(r)>0)&&new Set(items.map(rowId)).size===items.length;
function pageNumber(total) {
  if (mode!=='scale') return (__ITER%5)+1;
  // The same shallow/deeper page proportions for each cardinality, capped at the last full page.
  const max=Math.floor(total/20),pages=[1,2,Math.min(1000,max),Math.max(1,Math.floor(max/2)),max];
  return pages[__ITER%pages.length];
}
function checkPage(response,page,total,name,rowCheck) {
  const successful=record(response,name),value=successful?body(response):null;
  // Explicit 429 is a measured stop, not an unexplained response or valid payload. Its threshold stops escalation.
  if (response.status===429) {correctness.add(false,{name});return;}
  const valid=successful&&value?.page===page&&value?.pageSize===20&&value?.totalCount===total&&
    Array.isArray(value.items)&&value.items.length===20&&rowCheck(value.items);
  correctness.add(successful&&!valid,{name});
  check(response,{[name+' valid response']:()=>valid});
}
export default function({token}) {
  const p=pageNumber(rows), fp=pageNumber(rows/25);
  checkPage(http.get(base+'/api/weatherforecast/?page='+p+'&pageSize=20',params(token,'weather-page')),
    p,rows,'weather-page',uniqueIds);
  checkPage(http.post(base+'/api/datatable/WeatherForecasts/data',
    JSON.stringify({page:p,pageSize:20,sorting:[{id:'TemperatureC',desc:false}]}),params(token,'grid-sorted')),
    p,rows,'grid-sorted',items=>uniqueIds(items)&&items.every((r,i)=>Number.isInteger(temperature(r))&&(i===0||temperature(items[i-1])<=temperature(r))));
  checkPage(http.post(base+'/api/datatable/WeatherForecasts/data',
    JSON.stringify({page:fp,pageSize:20,sorting:[{id:'Id',desc:false}],filters:[{id:'TemperatureC',operator:'equals',value:0}]}),params(token,'grid-filtered')),
    fp,rows/25,'grid-filtered',items=>uniqueIds(items)&&items.every((r,i)=>temperature(r)===0&&(i===0||rowId(items[i-1])<rowId(r))));
  sleep(0.5);
}
export function handleSummary(data) {
  // Never publish setup_data (token), raw response bodies, credentials or arbitrary error text.
  return {['k6-'+mode+'-'+stage+'.json']:JSON.stringify({
    profile:mode,stage,rows,scenarios,metrics:data.metrics,root_group:data.root_group,
    durationMs:data.state?.testRunDurationMs
  },null,2)};
}
