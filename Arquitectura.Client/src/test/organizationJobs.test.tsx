import {act,cleanup,fireEvent,render,renderHook,screen,waitFor,within} from '@testing-library/react'
import {QueryClient,QueryClientProvider} from '@tanstack/react-query'
import {afterEach,beforeEach,describe,expect,it,vi} from 'vitest'
import {OrganizationScopeContext,organizationQueryKey,type OrganizationScope} from '@/components/organizations/organizationScope'
import {OrganizationJobsPanel} from '@/components/jobs/OrganizationJobsPanel'
import {useGeneratePdfJob} from '@/components/jobs/useGeneratePdfJob'
import {jobPolling,scopedJobsFilters} from '@/components/jobs/jobsQueries'
import {useCreateGridExport} from '@/components/data-grid/hooks/useGridExport'
import {canGeneratePdf,organizationJobsApi,parseJobsPage,type ScopedJob} from '@/services/organizationJobsApi'
import {organizationFailure,parseOrganizationId} from '@/services/organizationsApi'
import {useAuthStore,isCurrentSession} from '@/stores/authStore'
import {setUiLocale} from '@/lib/uiText'
import type {ReactNode} from 'react'

vi.mock('@/lib/theme',()=>({useTheme:()=>({resolvedTheme:'light'})}))
const orgId=parseOrganizationId('9007199254740993')!;const otherOrg=parseOrganizationId('9007199254740994')!;const requestId='9007199254740995'
const pdfId='84d2ac61-c7de-4e16-a4cf-80110c414e50';const gridId='94d2ac61-c7de-4e16-a4cf-80110c414e50';const documentId='a4d2ac61-c7de-4e16-a4cf-80110c414e50'
const grants=['jobs.read','jobs.manage','requests.read','documents.read','documents.write'];const createdAt='2026-12-26T01:00:00Z';const expiresAt='2027-01-01T01:00:00Z'
const pending:ScopedJob={id:pdfId,kind:'pdf-report',state:'pending',format:'pdf',createdAt,expiresAt,canDownload:false,canCancel:true,canRetry:false,errorCode:null}
const completed:ScopedJob={id:gridId,kind:'grid-export',state:'completed',format:'csv',createdAt,expiresAt,canDownload:true,canCancel:false,canRetry:false,errorCode:null}
const completePdf:ScopedJob={...pending,state:'completed',canDownload:true,canCancel:false}
const pdfStatus={id:pdfId,requestId,sourceVersion:'0000000000000001',locale:'es-ES',state:'Completed',documentId,errorCode:null,createdAt,expiresAt}
function page(items:unknown[],number=1,totalCount=items.length){return {items,page:number,pageSize:20,totalCount}}
function fixture(permissions=grants,organizationId=orgId){const controller=new AbortController();const epoch=useAuthStore.getState().sessionEpoch;const scope:OrganizationScope={organizationId,userId:7,sessionEpoch:epoch,revision:1,permissions,signal:controller.signal,isCurrent:()=>!controller.signal.aborted&&isCurrentSession(epoch),assertCurrent:()=>{if(!scope.isCurrent())throw new DOMException('Scope changed','AbortError')},invalidateAccess:vi.fn(()=>controller.abort())};return{scope,controller}}
function json(value:unknown,status=200){return new Response(JSON.stringify(value),{status,headers:{'Content-Type':'application/json'}})}
function view(scope:OrganizationScope,component:ReactNode,client=new QueryClient({defaultOptions:{queries:{retry:false}}})){return render(<OrganizationScopeContext.Provider value={scope}><QueryClientProvider client={client}>{component}</QueryClientProvider></OrganizationScopeContext.Provider>)}
beforeEach(()=>useAuthStore.getState().login({user:{id:7,email:'fixture@example.invalid',firstName:'Fixture',lastName:'User'},accessToken:'access-fixture',refreshToken:'refresh-fixture',expiresAt:new Date(Date.now()+3600000).toISOString()}))
afterEach(()=>{cleanup();vi.restoreAllMocks();useAuthStore.getState().logout();setUiLocale('es-ES')})

describe('scoped jobs contract',()=>{
  it('uses explicit org list page and never retains raw arguments or error text',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValue(json(page([{...pending,arguments:['must not surface'],error:'private text'},completed],2,44)))
    const result=await organizationJobsApi.list(scope,2,20,new AbortController().signal)
    expect(result).toEqual({ok:true,value:page([pending,completed],2,44)})
    expect(String(fetch.mock.calls[0][0])).toContain(`/api/organizations/${orgId}/jobs?page=2&pageSize=20`)
    expect(new Headers(fetch.mock.calls[0][1]?.headers).get('Authorization')).toBe('Bearer access-fixture')
    expect(new Headers(fetch.mock.calls[0][1]?.headers).has('X-API-Key')).toBe(false)
  })
  it('rejects contradictory action/state or privilege DTOs and unsupported retries',()=>{
    const {scope}=fixture();expect(parseJobsPage(page([{...pending,canRetry:true}]),scope,1,20)).toBeNull()
    expect(parseJobsPage(page([{...completed,canCancel:true}]),scope,1,20)).toBeNull()
    expect(parseJobsPage(page([{...pending,canDownload:true}]),scope,1,20)).toBeNull()
    expect(parseJobsPage(page([pending,pending]),scope,1,20)).toBeNull()
    expect(parseJobsPage(page([pending]),fixture(['jobs.read','requests.read.own']).scope,1,20)).toBeNull()
    expect(parseJobsPage(page([pending]),fixture(['jobs.read','requests.read','documents.read','documents.write']).scope,1,20)).toBeNull()
  })
  it('returns an expected permission failure as data and invalidates the lease',async()=>{
    const {scope}=fixture();vi.spyOn(globalThis,'fetch').mockResolvedValue(json({code:'ORGANIZATION_FORBIDDEN'},403));expect(await organizationJobsApi.list(scope,1,20,new AbortController().signal)).toEqual(organizationFailure('http',403,'ORGANIZATION_FORBIDDEN'));expect(scope.invalidateAccess).toHaveBeenCalled()
  })
  it('cancels only supported and authorized active PDF jobs without a client payload',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValue(new Response(null,{status:204}));const signal=new AbortController().signal
    expect(await organizationJobsApi.cancel(scope,pending,signal)).toEqual({ok:true,value:null})
    expect(String(fetch.mock.calls[0][0])).toContain(`/api/organizations/${orgId}/jobs/pdf-report/${pdfId}`);expect(fetch.mock.calls[0][1]?.method).toBe('DELETE');expect(fetch.mock.calls[0][1]?.body).toBeUndefined()
    expect(await organizationJobsApi.cancel(scope,completed,signal)).toEqual(organizationFailure('invalidRequest'))
    expect(await organizationJobsApi.cancel(fixture(['jobs.read','requests.read','documents.read','documents.write']).scope,pending,signal)).toEqual(organizationFailure('invalidRequest'));expect(fetch).toHaveBeenCalledTimes(1)
  })
  it('generates only explicit exact BIGINT request and locale, with current feature grants',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValue(json({...pdfStatus,state:'Pending',documentId:null,locale:'en-US'},202));const signal=new AbortController().signal
    expect(canGeneratePdf(grants)).toBe(true);expect(canGeneratePdf(['jobs.read','requests.read.own','documents.read','documents.write'])).toBe(false)
    expect((await organizationJobsApi.generatePdf(scope,requestId,'en-US',signal)).ok).toBe(true)
    expect(String(fetch.mock.calls[0][0])).toContain(`/api/documents/${orgId}/reports/${requestId}`);expect(JSON.parse(String(fetch.mock.calls[0][1]?.body))).toEqual({locale:'en-US'})
    expect(await organizationJobsApi.generatePdf(scope,'9007199254740993.0','es-ES',signal)).toEqual(organizationFailure('invalidRequest'));expect(fetch).toHaveBeenCalledTimes(1)
  })
  it('rejects a PDF state array instead of coercing it to a valid state',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValue(json({...pdfStatus,state:['Pending'],documentId:null},202))
    expect(await organizationJobsApi.generatePdf(scope,requestId,'es-ES',new AbortController().signal)).toEqual(organizationFailure('invalidResponse'));expect(fetch).toHaveBeenCalledTimes(1)
  })
  it('refreshes grid status and refuses a forged download URL; gets only fixed authorized route',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json({requestId:gridId,status:'Completed',downloadUrl:'https://outside.invalid/private'}));const signal=new AbortController().signal
    expect(await organizationJobsApi.download(scope,completed,signal)).toEqual(organizationFailure('http',409,'EXPORT_NOT_READY'));expect(fetch).toHaveBeenCalledTimes(1)
    const fixed=`/api/organizations/${orgId}/datatable/exports/${gridId}/download`
    fetch.mockResolvedValueOnce(json({requestId:gridId,status:'Completed',downloadUrl:fixed,error:'ignored'})).mockResolvedValueOnce(new Response('Id\n9007199254740995',{headers:{'Content-Type':'text/csv; charset=utf-8'}}))
    const result=await organizationJobsApi.download(scope,completed,signal);expect(result.ok).toBe(true);if(result.ok){expect(result.value.fileName).toBe(`grid-export-${gridId}.csv`);expect(result.value.blob.size).toBeGreaterThan(0)}
    expect(String(fetch.mock.calls[2][0])).toContain(fixed)
  })
  it('refreshes PDF status and downloads only an authorized document GUID, rejects content-type mismatch',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json(pdfStatus)).mockResolvedValueOnce(new Response('%PDF-test',{headers:{'Content-Type':'application/pdf'}}));const signal=new AbortController().signal
    expect((await organizationJobsApi.download(scope,completePdf,signal)).ok).toBe(true);expect(String(fetch.mock.calls[1][0])).toContain(`/api/documents/${orgId}/${documentId}/content`)
    fetch.mockResolvedValueOnce(json(pdfStatus)).mockResolvedValueOnce(new Response('html',{headers:{'Content-Type':'text/html'}}));expect(await organizationJobsApi.download(scope,completePdf,signal)).toEqual(organizationFailure('invalidResponse'))
  })
  it('a stale response cannot finish a download after switching scope',async()=>{
    const {scope,controller}=fixture();const deferred=Promise.withResolvers<Response>();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json(pdfStatus)).mockReturnValueOnce(deferred.promise)
    const promise=organizationJobsApi.download(scope,completePdf,new AbortController().signal);await waitFor(()=>expect(fetch).toHaveBeenCalledTimes(2));controller.abort();deferred.resolve(new Response('%PDF-test',{headers:{'Content-Type':'application/pdf'}}));await expect(promise).rejects.toMatchObject({name:'AbortError'});expect(fetch.mock.calls[1][1]?.signal?.aborted).toBe(true)
  })
  it('polls only nonexpired active jobs and stops an unchanged set after five minutes',()=>{
    const now=Date.parse(createdAt); const first=jobPolling([pending,completed],{key:'',until:0},now)
    expect(first.interval).toBe(3000);expect(jobPolling([pending],first.window,now+300_000).interval).toBe(false)
    expect(jobPolling([completed],first.window,now).interval).toBe(false);expect(jobPolling([{...pending,expiresAt:createdAt}],first.window,now).interval).toBe(false)
  })
  it('an actual scoped export hook settles and invalidates only its organization jobs cache',async()=>{
    const {scope}=fixture();const client=new QueryClient({defaultOptions:{queries:{retry:false}}});const own=organizationQueryKey(scope,['jobs',1,20],'es-ES');const foreign=organizationQueryKey(fixture(grants,otherOrg).scope,['jobs',1,20],'es-ES');client.setQueryData(own,'fixture');client.setQueryData(foreign,'fixture')
    vi.spyOn(globalThis,'fetch').mockResolvedValue(json({requestId:gridId,message:'Queued',downloadUrl:null,fileName:null},202))
    const wrapper=({children}:{children:ReactNode})=><OrganizationScopeContext.Provider value={scope}><QueryClientProvider client={client}>{children}</QueryClientProvider></OrganizationScopeContext.Provider>
    const {result}=renderHook(()=>useCreateGridExport('LabRequests'),{wrapper})
    await act(async()=>{await result.current.mutateAsync({page:1,pageSize:20,filters:[],sorting:[],search:null,allFiltered:false,format:'csv'})})
    expect(client.getQueryState(own)?.isInvalidated).toBe(true);expect(client.getQueryState(foreign)?.isInvalidated).toBe(false)
  })
  it('invalidates all locale pages of one lease and no other organization/Weather',async()=>{
    const {scope}=fixture();const other=fixture(grants,otherOrg).scope;const client=new QueryClient();const keys=[organizationQueryKey(scope,['jobs',1,20],'es-ES'),organizationQueryKey(scope,['jobs',2,20],'en-US'),organizationQueryKey(other,['jobs',1,20],'es-ES'),['grids','WeatherForecasts']]
    for(const key of keys)client.setQueryData(key,'fixture');await client.invalidateQueries(scopedJobsFilters(scope));expect(keys.map(key=>client.getQueryState(key)?.isInvalidated)).toEqual([true,true,false,false])
  })
})
describe('job panel',()=>{
  it('does not request or expose a jobs panel without jobs.read',()=>{
    const fetch=vi.spyOn(globalThis,'fetch');view(fixture(['requests.read']).scope,<OrganizationJobsPanel/>);expect(screen.queryByRole('region',{name:'Mis trabajos'})).not.toBeInTheDocument();expect(fetch).not.toHaveBeenCalled()
  })
  it('shows real states and supported actions; confirms cancellation before sending DELETE, never exposes retry or raw fields',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json(page([{...pending,error:'private stack',arguments:['fixture']},completed]))).mockResolvedValueOnce(new Response(null,{status:204})).mockResolvedValue(json(page([{...pending,state:'cancelled',canCancel:false},completed])))
    view(scope,<OrganizationJobsPanel/>);const panel=screen.getByRole('region',{name:'Mis trabajos'});expect(await within(panel).findByText('Pendiente')).toHaveAttribute('data-status-variant','warning');expect(within(panel).getByText('Completado')).toHaveAttribute('data-status-variant','success');expect(within(panel).queryByText(/private stack|fixture/)).not.toBeInTheDocument();expect(within(panel).queryByRole('button',{name:/reintentar/i})).not.toBeInTheDocument()
    fireEvent.click(within(panel).getByRole('button',{name:'Cancelar trabajo'}));expect(fetch).toHaveBeenCalledTimes(1);const alert=screen.getByRole('alertdialog');fireEvent.click(within(alert).getByRole('button',{name:'Confirmar cancelación'}));expect(await within(panel).findByText('Cancelado')).toHaveAttribute('data-status-variant','secondary');expect(fetch.mock.calls.some(([,init])=>init?.method==='DELETE')).toBe(true);expect(within(panel).queryByRole('button',{name:'Cancelar trabajo'})).not.toBeInTheDocument()
  })
  it('localizes a safe state, keeps no fake progress or unsupported cancel action for a read-only viewer',async()=>{
    const {scope}=fixture(['jobs.read','requests.read','documents.read']);vi.spyOn(globalThis,'fetch').mockImplementation(async()=>json(page([{...pending,canCancel:false}])));view(scope,<OrganizationJobsPanel/>);expect(await screen.findByText('Pendiente')).toHaveAttribute('data-status-variant','warning');expect(screen.queryByRole('progressbar')).not.toBeInTheDocument();expect(screen.queryByRole('button',{name:'Cancelar trabajo'})).not.toBeInTheDocument();act(()=>setUiLocale('en-US'));expect(await screen.findByText('Pending')).toHaveAttribute('data-status-variant','warning');expect(screen.getByRole('region',{name:'My jobs'})).toBeVisible()
  })
  it('paginates using server counts without displaying another page as placeholder',async()=>{
    const {scope}=fixture();const deferred=Promise.withResolvers<Response>();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json(page([completed],1,21))).mockReturnValueOnce(deferred.promise);view(scope,<OrganizationJobsPanel/>);expect(await screen.findByText('Completado')).toBeVisible();fireEvent.click(screen.getByRole('button',{name:'Siguiente'}));await waitFor(()=>expect(fetch).toHaveBeenCalledTimes(2));expect(screen.queryByText('Completado')).not.toBeInTheDocument();deferred.resolve(json(page([],2,21)));expect(await screen.findByText('No hay trabajos')).toBeVisible();expect(String(fetch.mock.calls[1][0])).toContain('page=2')
  })
  it('guards against duplicate PDF submission while a real request is pending',async()=>{
    const {scope}=fixture();const deferred=Promise.withResolvers<Response>();const fetch=vi.spyOn(globalThis,'fetch').mockReturnValueOnce(deferred.promise)
    function Action(){const pdf=useGeneratePdfJob();return <><button onClick={()=>{void pdf.generate(requestId)}}>Generate</button>{pdf.notice&&<p>{pdf.notice.text}</p>}</>}
    view(scope,<Action/>);const button=screen.getByRole('button',{name:'Generate'});fireEvent.click(button);fireEvent.click(button);await waitFor(()=>expect(fetch).toHaveBeenCalledTimes(1));deferred.resolve(json({...pdfStatus,state:'Pending',documentId:null},202));expect(await screen.findByText(/Informe solicitado/)).toBeVisible();expect(fetch).toHaveBeenCalledTimes(1)
  })
})
