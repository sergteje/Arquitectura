import {act,cleanup,fireEvent,render,screen,waitFor,within} from '@testing-library/react'
import {QueryClient,QueryClientProvider} from '@tanstack/react-query'
import {afterEach,beforeEach,describe,expect,it,vi} from 'vitest'
import {OrganizationScopeContext,type OrganizationScope} from '@/components/organizations/organizationScope'
import {LabRequestWorkflowActions} from '@/components/requests/LabRequestWorkflowActions'
import {LabRequestWorkflowHistory} from '@/components/requests/LabRequestWorkflowHistory'
import {LabRequestEditor} from '@/components/requests/LabRequestEditor'
import {OrganizationInbox} from '@/components/notifications/OrganizationInbox'
import {parseInboxPage} from '@/services/organizationNotificationsApi'
import {availableWorkflowActions,createWorkflowIntent,executeWorkflowIntent,getWorkflowHistory,parseWorkflowHistory,parseWorkflowReceipt,type WorkflowIntent} from '@/services/labRequestWorkflowApi'
import {parseLabRequest,type LabRequest} from '@/services/labRequestsApi'
import {organizationFailure,parseOrganizationId} from '@/services/organizationsApi'
import {useAuthStore,isCurrentSession} from '@/stores/authStore'
import {setUiLocale} from '@/lib/uiText'
import type {ReactNode} from 'react'

const orgId=parseOrganizationId('9007199254740993')!,otherOrg=parseOrganizationId('9007199254740994')!,requestId='9007199254740995',version='0000000000000001',nextVersion='0000000000000002',time='2026-12-26T01:00:00Z'
const broad=['requests.read','requests.write','requests.approve','requests.execute','requests.notes.read']
const submitted:LabRequest={organizationId:orgId,requestId,subject:'Request fixture',notes:'Note',state:'submitted',version,createdAtUtc:time,updatedAtUtc:time,lines:[{lineNumber:1,text:'Line'}],canSubmit:false,canApprove:true,canReject:true,canExecute:false}
const draft:LabRequest={...submitted,state:'draft',canSubmit:true,canApprove:false,canReject:false}
const approved:LabRequest={...submitted,state:'approved',version:nextVersion,canApprove:false,canReject:false,canExecute:true}
const receipt={organizationId:orgId,requestId,state:'approved',version:nextVersion,transitionedAtUtc:time}
const historyPage={items:[{action:'submitted',previousState:'draft',state:'submitted',occurredAtUtc:time},{action:'created',previousState:null,state:'draft',occurredAtUtc:time}],totalCount:2,page:1,pageSize:20}
function fixture(permissions=broad,organizationId=orgId){const controller=new AbortController();const epoch=useAuthStore.getState().sessionEpoch;const scope:OrganizationScope={organizationId,userId:7,sessionEpoch:epoch,revision:1,permissions,signal:controller.signal,isCurrent:()=>!controller.signal.aborted&&isCurrentSession(epoch),assertCurrent:()=>{if(!scope.isCurrent())throw new DOMException('Scope changed','AbortError')},invalidateAccess:vi.fn(()=>controller.abort())};return{scope,controller}}
function json(value:unknown,status=200){return new Response(JSON.stringify(value),{status,headers:{'Content-Type':'application/json'}})}
function view(scope:OrganizationScope,component:ReactNode,client=new QueryClient({defaultOptions:{queries:{retry:false}}})){return render(<OrganizationScopeContext.Provider value={scope}><QueryClientProvider client={client}>{component}</QueryClientProvider></OrganizationScopeContext.Provider>)}
function intent(scope:OrganizationScope,record=submitted,action:'approve'|'reject'|'execute'|'submit'='approve'):WorkflowIntent{const result=createWorkflowIntent(scope,record,action,()=> 'fixture-key:1');if(!result.ok)throw new Error('test intent unavailable');return result.value}
beforeEach(()=>useAuthStore.getState().login({user:{id:7,email:'fixture@example.invalid',firstName:'Fixture',lastName:'User'},accessToken:'access-fixture',refreshToken:'refresh-fixture',expiresAt:new Date(Date.now()+3600000).toISOString()}))
afterEach(()=>{cleanup();vi.restoreAllMocks();useAuthStore.getState().logout();setUiLocale('es-ES')})

describe('orthogonal workflow rules and immutable intent',()=>{
  it('requires server flags, source state and explicit independent grants; submit does not imply Notes',()=>{
    expect(availableWorkflowActions(draft,['requests.read','requests.write'])).toEqual(['submit'])
    expect(availableWorkflowActions(draft,['requests.read.own','requests.write','requests.notes.read'])).toEqual([])
    expect(availableWorkflowActions(submitted,['requests.read','requests.approve'])).toEqual(['approve','reject'])
    expect(availableWorkflowActions(submitted,['requests.read','requests.execute'])).toEqual([])
    expect(availableWorkflowActions(approved,['requests.read','requests.execute'])).toEqual(['execute'])
    expect(availableWorkflowActions(approved,['requests.read','requests.approve'])).toEqual([])
    expect(availableWorkflowActions({...submitted,canApprove:undefined,canReject:undefined},broad)).toEqual([])
    expect(availableWorkflowActions({...submitted,state:'rejected',canExecute:true},broad)).toEqual([])
  })
  it('parses additive boolean flags and all states while failing closed on malformed flags',()=>{
    const {scope}=fixture();expect(parseLabRequest(approved,scope)).toMatchObject({state:'approved',canExecute:true})
    expect(parseLabRequest({...approved,canExecute:'true'},scope)).toBeNull()
    const old=parseLabRequest({...draft,canSubmit:undefined},scope);expect(old?.canSubmit).toBeUndefined();expect(availableWorkflowActions(old!,broad)).toEqual([])
  })
  it('validates canonical exact same-org IDs, version, action and opaque key before creating intent',()=>{
    const {scope}=fixture();const key=vi.fn(()=> 'explicit-key');const built=createWorkflowIntent(scope,submitted,'approve',key);expect(built.ok).toBe(true);if(built.ok){expect(Object.isFrozen(built.value)).toBe(true);expect(built.value.lease).toBe(scope);expect(built.value.requestId).toBe(requestId);expect(built.value.version).toBe(version)}
    expect(createWorkflowIntent(scope,{...submitted,organizationId:otherOrg},'approve',key)).toEqual(organizationFailure('invalidRequest'));expect(createWorkflowIntent(scope,{...submitted,requestId:'9007199254740995.0'},'approve',key)).toEqual(organizationFailure('invalidRequest'));expect(key).toHaveBeenCalledTimes(1)
    expect(createWorkflowIntent(scope,submitted,'approve',()=> 'bad key')).toEqual(organizationFailure('invalidRequest'))
  })
  it('rejects mismatched receipt org/request/state/version and decodes the timestamp of actual action',()=>{
    const {scope}=fixture();const command=intent(scope);expect(parseWorkflowReceipt(receipt,command)).toEqual({organizationId:orgId,requestId,state:'approved',version:nextVersion,occurredAtUtc:time})
    expect(parseWorkflowReceipt({...receipt,requestId:'9007199254740996'},command)).toBeNull();expect(parseWorkflowReceipt({...receipt,organizationId:otherOrg},command)).toBeNull();expect(parseWorkflowReceipt({...receipt,state:'rejected'},command)).toBeNull();expect(parseWorkflowReceipt({...receipt,version},command)).toBeNull();expect(parseWorkflowReceipt({...receipt,transitionedAtUtc:'invalid'},command)).toBeNull()
    const submission=intent(scope,draft,'submit');expect(parseWorkflowReceipt({organizationId:orgId,requestId,state:'submitted',version:nextVersion,submittedAtUtc:time},submission)).toMatchObject({state:'submitted',occurredAtUtc:time})
  })
  it('sends exact route/version/key and replays only the same frozen intent, not a new key',async()=>{
    const {scope}=fixture();const command=intent(scope);const fetch=vi.spyOn(globalThis,'fetch').mockRejectedValueOnce(new Error('uncertain transport')).mockResolvedValueOnce(json(receipt));const signal=new AbortController().signal
    await expect(executeWorkflowIntent(scope,command,signal)).rejects.toThrow('uncertain transport');expect((await executeWorkflowIntent(scope,command,signal)).ok).toBe(true)
    for(const [url,init] of fetch.mock.calls){expect(String(url)).toContain(`/api/organizations/${orgId}/lab-requests/${requestId}/transitions/approve`);expect(init?.method).toBe('POST');expect(new Headers(init?.headers).get('Idempotency-Key')).toBe('fixture-key:1');expect(JSON.parse(String(init?.body))).toEqual({version});expect(new Headers(init?.headers).get('Authorization')).toBe('Bearer access-fixture')}
  })
  it('does not re-use an intent in a different lease even for the same organization',async()=>{
    const {scope}=fixture();const command=intent(scope);const fetch=vi.spyOn(globalThis,'fetch');expect(await executeWorkflowIntent(fixture().scope,command,new AbortController().signal)).toEqual(organizationFailure('invalidRequest'));expect(await executeWorkflowIntent(fixture(broad,otherOrg).scope,command,new AbortController().signal)).toEqual(organizationFailure('invalidRequest'));expect(fetch).not.toHaveBeenCalled()
  })
  it('separation business 403 preserves verified scope; generic/organization 403 invalidates',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json({code:'LAB_REQUEST_SEPARATION_REQUIRED'},403)).mockResolvedValueOnce(json({code:'ORGANIZATION_FORBIDDEN'},403)).mockResolvedValueOnce(json({},403));const signal=new AbortController().signal
    expect(await executeWorkflowIntent(scope,intent(scope),signal)).toEqual(organizationFailure('http',403,'LAB_REQUEST_SEPARATION_REQUIRED'));expect(scope.isCurrent()).toBe(true);expect(scope.invalidateAccess).not.toHaveBeenCalled()
    expect(await executeWorkflowIntent(scope,intent(scope),signal)).toEqual(organizationFailure('http',403,'ORGANIZATION_FORBIDDEN'));expect(scope.invalidateAccess).toHaveBeenCalledTimes(1)
    const other=fixture().scope;await executeWorkflowIntent(other,intent(other),signal);expect(other.invalidateAccess).toHaveBeenCalledTimes(1);expect(fetch).toHaveBeenCalledTimes(3)
  })
  it('cancels a late result on scope switch even if fetch ignores the signal',async()=>{
    const {scope,controller}=fixture();const deferred=Promise.withResolvers<Response>();const fetch=vi.spyOn(globalThis,'fetch').mockReturnValue(deferred.promise);const promise=executeWorkflowIntent(scope,intent(scope),new AbortController().signal);await waitFor(()=>expect(fetch).toHaveBeenCalled());controller.abort();deferred.resolve(json(receipt));await expect(promise).rejects.toMatchObject({name:'AbortError'});expect(fetch.mock.calls[0][1]?.signal?.aborted).toBe(true)
  })
})
describe('real history projection',()=>{
  it('parses only safe transition history and rejects contradictory states/action or pagination',()=>{
    expect(parseWorkflowHistory({...historyPage,items:[{...historyPage.items[0],actorId:7,notes:'private',correlation:'private'},historyPage.items[1]]},1,20)).toEqual(historyPage)
    expect(parseWorkflowHistory({...historyPage,items:[{action:'approved',previousState:'draft',state:'approved',occurredAtUtc:time}]},1,20)).toBeNull();expect(parseWorkflowHistory({...historyPage,page:2},1,20)).toBeNull()
  })
  it('uses explicit scoped page route for own read grant without Notes',async()=>{
    const {scope}=fixture(['requests.read.own']);const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValue(json(historyPage));expect(await getWorkflowHistory(scope,requestId,1,20,new AbortController().signal)).toEqual({ok:true,value:historyPage});expect(String(fetch.mock.calls[0][0])).toContain(`/api/organizations/${orgId}/lab-requests/${requestId}/history?page=1&pageSize=20`)
  })
  it('renders actual returned history only, no synthetic event or raw payload, localized labels',async()=>{
    const {scope}=fixture(['requests.read.own']);vi.spyOn(globalThis,'fetch').mockImplementation(async()=>json({...historyPage,items:[{...historyPage.items[0],actorId:7,notes:'private'},historyPage.items[1]]}));view(scope,<LabRequestWorkflowHistory requestId={requestId}/>);const region=screen.getByRole('region',{name:'Historial de la solicitud'});expect(await within(region).findByText('Envío')).toBeVisible();expect(within(region).getByText('Borrador → Enviada')).toBeVisible();expect(within(region).getAllByRole('listitem')).toHaveLength(2);expect(within(region).queryByText('private')).not.toBeInTheDocument();act(()=>setUiLocale('en-US'));expect(await screen.findByText('Submission')).toBeVisible();expect(screen.getByText('Draft → Submitted')).toBeVisible()
  })
})
describe('workflow action UI',()=>{
  const props={disabled:false,dirty:false,onStateChange:vi.fn(),onReload:vi.fn()}
  it('does not send until explicit confirmation and waits for real receipt',async()=>{
    const {scope}=fixture();const deferred=Promise.withResolvers<Response>();const fetch=vi.spyOn(globalThis,'fetch').mockReturnValue(deferred.promise);const commit=vi.fn()
    view(scope,<LabRequestWorkflowActions record={submitted} {...props} onCommitted={commit}/>);fireEvent.click(screen.getByRole('button',{name:'Aprobar solicitud'}));expect(fetch).not.toHaveBeenCalled();const confirm=screen.getByRole('alertdialog');fireEvent.click(within(confirm).getByRole('button',{name:'Confirmar acción'}));await waitFor(()=>expect(fetch).toHaveBeenCalledTimes(1));expect(screen.getByText('Confirmando transición…')).toHaveAttribute('data-feedback-tone','info');expect(commit).not.toHaveBeenCalled();expect(screen.getByRole('button',{name:'Rechazar solicitud'})).toBeDisabled();deferred.resolve(json(receipt));await waitFor(()=>expect(commit).toHaveBeenCalledWith({organizationId:orgId,requestId,state:'approved',version:nextVersion,occurredAtUtc:time}))
  })
  it('uncertain outcome offers only recover-original-receipt and uses exact same header/body on explicit retry',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockRejectedValueOnce(new Error('network')).mockResolvedValueOnce(json(receipt));const commit=vi.fn();view(scope,<LabRequestWorkflowActions record={submitted} {...props} onCommitted={commit}/>);fireEvent.click(screen.getByRole('button',{name:'Aprobar solicitud'}));fireEvent.click(screen.getByRole('button',{name:'Confirmar acción'}));const recover=await screen.findByRole('button',{name:'Recuperar el mismo recibo'});expect(screen.getByRole('alert')).toHaveAttribute('data-feedback-tone','warning');expect(screen.getByRole('button',{name:'Aprobar solicitud'})).toBeDisabled();expect(screen.getByRole('button',{name:'Rechazar solicitud'})).toBeDisabled();expect(fetch).toHaveBeenCalledTimes(1);fireEvent.click(recover);await waitFor(()=>expect(commit).toHaveBeenCalledTimes(1));expect(new Headers(fetch.mock.calls[0][1]?.headers).get('Idempotency-Key')).toBe(new Headers(fetch.mock.calls[1][1]?.headers).get('Idempotency-Key'));expect(fetch.mock.calls[0][1]?.body).toBe(fetch.mock.calls[1][1]?.body);expect(fetch.mock.calls[0][0]).toBe(fetch.mock.calls[1][0])
  })
  it('shows localized separation denial without losing organization, and confirmed conflict requires explicit reload',async()=>{
    const {scope}=fixture();vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json({code:'LAB_REQUEST_SEPARATION_REQUIRED'},403));const reload=vi.fn();view(scope,<LabRequestWorkflowActions record={submitted} {...props} onReload={reload} onCommitted={vi.fn()}/>);fireEvent.click(screen.getByRole('button',{name:'Aprobar solicitud'}));fireEvent.click(screen.getByRole('button',{name:'Confirmar acción'}));expect(await screen.findByText('No puedes aprobar ni rechazar una solicitud que hayas creado o enviado.')).toBeVisible();expect(scope.isCurrent()).toBe(true);expect(scope.invalidateAccess).not.toHaveBeenCalled();expect(screen.queryByRole('button',{name:'Recuperar el mismo recibo'})).not.toBeInTheDocument();fireEvent.click(screen.getByRole('button',{name:'Volver a cargar'}));expect(reload).toHaveBeenCalledTimes(1)
  })
  it('a stale version conflict never automatically creates a new key or retries',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValue(json({code:'LAB_REQUEST_CONFLICT'},409));const reload=vi.fn();view(scope,<LabRequestWorkflowActions record={approved} {...props} onReload={reload} onCommitted={vi.fn()}/>);fireEvent.click(screen.getByRole('button',{name:'Ejecutar solicitud'}));fireEvent.click(screen.getByRole('button',{name:'Confirmar acción'}));expect(await screen.findByText(/La solicitud ha cambiado/)).toBeVisible();expect(fetch).toHaveBeenCalledTimes(1);expect(screen.queryByRole('button',{name:'Recuperar el mismo recibo'})).not.toBeInTheDocument();expect(screen.getByRole('button',{name:'Ejecutar solicitud'})).toBeDisabled();fireEvent.click(screen.getByRole('button',{name:'Volver a cargar'}));expect(reload).toHaveBeenCalledTimes(1)
  })
  it('integrates detail: dirty draft cannot submit; after receipt reloads actual detail and history before showing submitted',async()=>{
    const {scope}=fixture();let sent=false;const fresh=Promise.withResolvers<Response>();const fetch=vi.spyOn(globalThis,'fetch').mockImplementation(async(url,init)=>{
      const path=String(url)
      if(path.includes('/history?'))return json(sent?historyPage:{items:[historyPage.items[1]],totalCount:1,page:1,pageSize:20})
      if(path.endsWith('/custom-fields'))return json({schemaVersion:version,fields:[]})
      if(path.endsWith('/submit')&&init?.method==='POST'){sent=true;return json({organizationId:orgId,requestId,state:'submitted',version:nextVersion,submittedAtUtc:time})}
      if(path.endsWith('/'+requestId))return sent?fresh.promise:json(draft)
      return json({},404)
    })
    view(scope,<LabRequestEditor id={requestId} onCancel={vi.fn()} onSuccess={vi.fn()} onStatusChange={vi.fn()}/>);const subject=await screen.findByLabelText('Asunto');fireEvent.change(subject,{target:{value:'Dirty'}});expect(screen.getByRole('button',{name:'Enviar solicitud'})).toBeDisabled();expect(screen.getByText('Guarda los cambios antes de realizar una transición.')).toBeVisible();fireEvent.change(subject,{target:{value:draft.subject}});fireEvent.click(screen.getByRole('button',{name:'Enviar solicitud'}));fireEvent.click(screen.getByRole('button',{name:'Confirmar acción'}));await waitFor(()=>expect(fetch.mock.calls.some(([url])=>String(url).endsWith('/submit'))).toBe(true));expect(await screen.findByRole('status')).toHaveTextContent('Cargando solicitud');expect(screen.queryByText('Enviada',{exact:true})).not.toBeInTheDocument();fresh.resolve(json({...submitted,version:nextVersion,canApprove:false,canReject:false}));expect(await screen.findByText(/Transición confirmada: Enviada/)).toBeVisible();expect(await screen.findByText('Envío',{exact:true})).toBeVisible();expect(screen.queryByRole('button',{name:'Guardar',exact:true})).not.toBeInTheDocument()
  })
  it('can submit a read-only detail with broad write but without Notes permission',async()=>{
    const {scope}=fixture(['requests.read','requests.write']);vi.spyOn(globalThis,'fetch').mockImplementation(async url=>String(url).includes('/history?')?json(historyPage):json({...draft,notes:null}));view(scope,<LabRequestEditor id={requestId} onCancel={vi.fn()} onSuccess={vi.fn()} onStatusChange={vi.fn()}/>);expect(await screen.findByLabelText('Asunto')).toBeDisabled();expect(screen.queryByLabelText('Notas')).not.toBeInTheDocument();expect(screen.getByRole('button',{name:'Enviar solicitud'})).toBeEnabled();expect(screen.queryByRole('button',{name:'Guardar',exact:true})).not.toBeInTheDocument()
  })
})


describe('workflow notification kind evolution',()=>{
  it('renders actual approved, rejected and executed inbox events with localized labels; unknown kinds remain rejected',async()=>{
    const {scope}=fixture(['notifications.read.own','requests.read.own']);const items=['executed','rejected','approved'].map((state,index)=>({notificationId:(9007199254741010n-BigInt(index)).toString(),requestId,kindCode:`lab-request.${state}`,occurredAtUtc:time,isRead:false}));const page={items,nextBeforeId:null,unreadCount:'3'};expect(parseInboxPage(page,null,30)?.items).toHaveLength(3);expect(parseInboxPage({...page,items:[{...items[0],kindCode:'lab-request.unknown'}]},null,30)).toBeNull()
    vi.spyOn(globalThis,'fetch').mockImplementation(async()=>json(page));view(scope,<OrganizationInbox/>);await screen.findByText('3 sin leer');fireEvent.click(screen.getByRole('button',{name:'Notificaciones'}));expect(await screen.findByText('Solicitud aprobada')).toBeVisible();expect(screen.getByText('Solicitud rechazada')).toBeVisible();expect(screen.getByText('Solicitud ejecutada')).toBeVisible();act(()=>setUiLocale('en-US'));expect(await screen.findByText('Request approved')).toBeVisible();expect(screen.getByText('Request rejected')).toBeVisible();expect(screen.getByText('Request executed')).toBeVisible()
  })
})
