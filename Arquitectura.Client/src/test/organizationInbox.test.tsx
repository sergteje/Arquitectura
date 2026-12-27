import {act,cleanup,fireEvent,render,renderHook,screen,waitFor,within} from '@testing-library/react'
import {QueryClient,QueryClientProvider} from '@tanstack/react-query'
import {afterEach,beforeEach,describe,expect,it,vi} from 'vitest'
import {OrganizationScopeContext,organizationQueryKey,type OrganizationScope} from '@/components/organizations/organizationScope'
import {OrganizationInbox} from '@/components/notifications/OrganizationInbox'
import {useInboxWake,type InboxWakeHandlers,type InboxWakeTransport} from '@/components/notifications/useInboxWake'
import {inboxFilters} from '@/components/notifications/inboxQueries'
import {organizationNotificationsApi,parseInboxPage,type InboxNotification} from '@/services/organizationNotificationsApi'
import {organizationFailure,parseOrganizationId} from '@/services/organizationsApi'
import {useAuthStore,isCurrentSession} from '@/stores/authStore'
import {setUiLocale} from '@/lib/uiText'
import type {ReactNode} from 'react'

const orgId=parseOrganizationId('9007199254740993')!;const otherOrg=parseOrganizationId('9007199254740994')!;const firstId='9007199254740995';const requestId='9007199254740996';const grants=['notifications.read.own','requests.read.own'];const occurredAtUtc='2026-12-26T01:00:00Z';const bigCount='9007199254740993'
const entry:InboxNotification={notificationId:firstId,requestId,kindCode:'lab-request.created',occurredAtUtc,isRead:false}
const result=(items:unknown[],unreadCount='1',nextBeforeId:string|null=null)=>({items,unreadCount,nextBeforeId})
function fixture(permissions=grants,organizationId=orgId){const controller=new AbortController();const epoch=useAuthStore.getState().sessionEpoch;const scope:OrganizationScope={organizationId,userId:7,sessionEpoch:epoch,revision:1,permissions,signal:controller.signal,isCurrent:()=>!controller.signal.aborted&&isCurrentSession(epoch),assertCurrent:()=>{if(!scope.isCurrent())throw new DOMException('Scope changed','AbortError')},invalidateAccess:vi.fn(()=>controller.abort())};return{scope,controller}}
function json(value:unknown,status=200){return new Response(JSON.stringify(value),{status,headers:{'Content-Type':'application/json'}})}
function view(scope:OrganizationScope,component:ReactNode,client=new QueryClient({defaultOptions:{queries:{retry:false}}})){return render(<OrganizationScopeContext.Provider value={scope}><QueryClientProvider client={client}>{component}</QueryClientProvider></OrganizationScopeContext.Provider>)}
beforeEach(()=>useAuthStore.getState().login({user:{id:7,email:'fixture@example.invalid',firstName:'Fixture',lastName:'User'},accessToken:'access-fixture',refreshToken:'refresh-fixture',expiresAt:new Date(Date.now()+3600000).toISOString()}))
afterEach(()=>{cleanup();vi.restoreAllMocks();vi.useRealTimers();useAuthStore.getState().logout();setUiLocale('es-ES')})

describe('scoped inbox Result API',()=>{
  it('omits empty cursor, preserves exact BIGINTs and drops arbitrary actor/Notes/payload fields',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValue(json(result([{...entry,actor:'private',notes:'private',payload:'private'}],bigCount)))
    const actual=await organizationNotificationsApi.list(scope,null,30,new AbortController().signal)
    expect(actual).toEqual({ok:true,value:result([entry],bigCount)});const url=String(fetch.mock.calls[0][0]);expect(url).toContain(`/api/organizations/${orgId}/notifications?limit=30`);expect(url).not.toContain('beforeId');expect(new Headers(fetch.mock.calls[0][1]?.headers).get('Authorization')).toBe('Bearer access-fixture')
  })
  it('requires canonical ordered IDs and cursor, count and kind; never guesses next page',()=>{
    expect(parseInboxPage(result([entry],bigCount),null,30)).toEqual(result([entry],bigCount))
    expect(parseInboxPage(result([entry],bigCount,firstId),null,30)).toBeNull()
    expect(parseInboxPage(result([entry],bigCount,firstId),null,1)).not.toBeNull()
    expect(parseInboxPage(result([entry],bigCount),firstId,30)).toBeNull()
    expect(parseInboxPage(result([entry,entry],bigCount),null,30)).toBeNull()
    expect(parseInboxPage(result([{...entry,notificationId:9007199254740996}],bigCount),null,30)).toBeNull()
    expect(parseInboxPage(result([{...entry,kindCode:'unknown'}],bigCount),null,30)).toBeNull()
    expect(parseInboxPage(result([entry],'0'),null,30)).toBeNull()
  })
  it('sends exact cursor and idempotent mark without a request payload; expected 404 is data',async()=>{
    const {scope}=fixture();const before='9007199254740997';const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json(result([entry]))).mockResolvedValueOnce(new Response(null,{status:204})).mockResolvedValueOnce(json({code:'NOTIFICATION_NOT_FOUND'},404));const signal=new AbortController().signal
    expect((await organizationNotificationsApi.list(scope,before,30,signal)).ok).toBe(true);expect(String(fetch.mock.calls[0][0])).toContain('beforeId='+before)
    expect(await organizationNotificationsApi.markRead(scope,firstId,signal)).toEqual({ok:true,value:null});expect(String(fetch.mock.calls[1][0])).toContain(`/notifications/${firstId}/read`);expect(fetch.mock.calls[1][1]?.method).toBe('PUT');expect(fetch.mock.calls[1][1]?.body).toBeUndefined()
    expect(await organizationNotificationsApi.markRead(scope,firstId,signal)).toEqual(organizationFailure('http',404,'NOTIFICATION_NOT_FOUND'));expect(scope.invalidateAccess).not.toHaveBeenCalled()
  })
  it('rejects invalid client identifiers before fetch and returns permission denial with scope invalidation',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValue(json({code:'ORGANIZATION_FORBIDDEN'},403));const signal=new AbortController().signal
    expect(await organizationNotificationsApi.list(scope,'',30,signal)).toEqual(organizationFailure('invalidRequest'));expect(await organizationNotificationsApi.markRead(scope,'../../bad',signal)).toEqual(organizationFailure('invalidRequest'));expect(fetch).not.toHaveBeenCalled()
    expect(await organizationNotificationsApi.list(scope,null,30,signal)).toEqual(organizationFailure('http',403,'ORGANIZATION_FORBIDDEN'));expect(scope.invalidateAccess).toHaveBeenCalled()
  })
  it('a delayed response after scope switch cannot complete and its signal is aborted',async()=>{
    const {scope,controller}=fixture();const deferred=Promise.withResolvers<Response>();const fetch=vi.spyOn(globalThis,'fetch').mockReturnValue(deferred.promise)
    const promise=organizationNotificationsApi.list(scope,null,30,new AbortController().signal);await waitFor(()=>expect(fetch).toHaveBeenCalled());controller.abort();deferred.resolve(json(result([entry])));await expect(promise).rejects.toMatchObject({name:'AbortError'});expect(fetch.mock.calls[0][1]?.signal?.aborted).toBe(true)
  })
  it('invalidate all inbox cursors and locale variants in one lease without touching another organization or Weather',async()=>{
    const {scope}=fixture();const other=fixture(grants,otherOrg).scope;const client=new QueryClient();const keys=[organizationQueryKey(scope,['inbox','page',null,30],'es-ES'),organizationQueryKey(scope,['inbox','page',firstId,30],'en-US'),organizationQueryKey(other,['inbox','page',null,30]),['grids','WeatherForecasts']]
    for(const key of keys)client.setQueryData(key,'fixture');await client.invalidateQueries(inboxFilters(scope));expect(keys.map(key=>client.getQueryState(key)?.isInvalidated)).toEqual([true,true,false,false])
  })
})
describe('zero payload wake lifecycle',()=>{
  function controlled(){let handlers:InboxWakeHandlers|undefined;const start=vi.fn(async()=>{});const stop=vi.fn(async()=>{});const transport:InboxWakeTransport={create:vi.fn((_scope,_signal,captured)=>{handlers=captured;return{start,stop}})};return{transport,start,stop,handlers:()=>handlers!}}
  it('coalesces zero argument hints, ignores payloads, refreshes after ready/reconnect, stops on scope abort',()=>{
    vi.useFakeTimers();const {scope,controller}=fixture();const fake=controlled();const invalidate=vi.fn();const {result}=renderHook(()=>useInboxWake(scope,fake.transport,invalidate))
    expect(fake.start).toHaveBeenCalledTimes(1);expect(result.current).toBe(false);act(()=>fake.handlers().onReady());expect(result.current).toBe(true);act(()=>vi.advanceTimersByTime(500));expect(invalidate).toHaveBeenCalledTimes(1)
    act(()=>{fake.handlers().onHint({payload:'do not interpret'});vi.advanceTimersByTime(500)});expect(invalidate).toHaveBeenCalledTimes(1)
    act(()=>{fake.handlers().onHint();fake.handlers().onHint();vi.advanceTimersByTime(500)});expect(invalidate).toHaveBeenCalledTimes(2)
    act(()=>fake.handlers().onDisconnected());expect(result.current).toBe(false);act(()=>{fake.handlers().onReady();vi.advanceTimersByTime(500)});expect(result.current).toBe(true);expect(invalidate).toHaveBeenCalledTimes(3)
    act(()=>{fake.handlers().onHint();controller.abort();fake.handlers().onReady();vi.advanceTimersByTime(1000)});expect(fake.stop).toHaveBeenCalledTimes(1);expect(invalidate).toHaveBeenCalledTimes(3)
  })
  it('switching scope stops the old connection; obsolete callbacks cannot refresh the new lease',()=>{
    vi.useFakeTimers();const old=fixture().scope;const current=fixture(grants,otherOrg).scope;const fake=controlled();const invalidate=vi.fn();const {rerender}=renderHook(({scope})=>useInboxWake(scope,fake.transport,invalidate),{initialProps:{scope:old}});const previous=fake.handlers();rerender({scope:current});expect(fake.stop).toHaveBeenCalledTimes(1)
    act(()=>{previous.onReady();previous.onHint();vi.advanceTimersByTime(500)});expect(invalidate).not.toHaveBeenCalled();act(()=>{fake.handlers().onReady();vi.advanceTimersByTime(500)});expect(invalidate).toHaveBeenCalledTimes(1)
  })
  it('failed connection uses fallback instead of blocking REST',async()=>{
    const {scope}=fixture();const stop=vi.fn(async()=>{});const transport:InboxWakeTransport={create:()=>({start:()=>Promise.reject(new Error('private transport data')),stop})};const invalidate=vi.fn();const {result}=renderHook(()=>useInboxWake(scope,transport,invalidate));await waitFor(()=>expect(stop).toHaveBeenCalled());expect(result.current).toBe(false)
  })
})
describe('inbox UI',()=>{
  it('does not mount or read without explicit notification and request permission',()=>{
    const fetch=vi.spyOn(globalThis,'fetch');view(fixture(['notifications.read.own']).scope,<OrganizationInbox/>);expect(screen.queryByRole('region',{name:'Actividad de la empresa'})).not.toBeInTheDocument();expect(fetch).not.toHaveBeenCalled()
  })
  it('shows exact unread count, localized literal request identity, marks only on explicit action and refetches',async()=>{
    const {scope}=fixture();let read=false;const fetch=vi.spyOn(globalThis,'fetch').mockImplementation(async(_url,init)=>{if(init?.method==='PUT'){read=true;return new Response(null,{status:204})}return json(result([{...entry,isRead:read}],read?'9007199254740992':bigCount))})
    view(scope,<OrganizationInbox/>);const panel=screen.getByRole('region',{name:'Actividad de la empresa'});expect(await within(panel).findByText(`${new Intl.NumberFormat('es-ES').format(BigInt(bigCount))} sin leer`)).toBeVisible();fireEvent.click(within(panel).getByRole('button',{name:'Notificaciones'}));expect(await within(panel).findByText('Solicitud creada')).toBeVisible();expect(within(panel).getByText(`Solicitud ${requestId}`,{exact:true})).toBeVisible();expect(within(panel).getByText('Sin leer',{exact:true})).toHaveAttribute('data-status-tone','info');expect(within(panel).getByRole('listitem')).toHaveAttribute('data-notification-read','false');expect(fetch.mock.calls.some(([,init])=>init?.method==='PUT')).toBe(false)
    fireEvent.click(await within(panel).findByRole('button',{name:`Marcar notificación ${firstId} como leída`}));expect(await within(panel).findByText('Leída',{exact:true})).toHaveAttribute('data-status-tone','neutral');expect(within(panel).getByRole('listitem')).toHaveAttribute('data-notification-read','true');expect(within(panel).queryByRole('button',{name:/Marcar notificación/})).not.toBeInTheDocument();expect(await within(panel).findByText(`${new Intl.NumberFormat('es-ES').format(9007199254740992n)} sin leer`)).toBeVisible();expect(fetch.mock.calls.filter(([,init])=>init?.method==='PUT')).toHaveLength(1)
    act(()=>setUiLocale('en-US'));expect(await screen.findByText('Request created')).toBeVisible();expect(screen.getByText(`Request ${requestId}`,{exact:true})).toBeVisible()
  })
  it('uses exact server cursor and no previous page as placeholder while loading older results',async()=>{
    const {scope}=fixture();const items=Array.from({length:30},(_,index)=>({...entry,notificationId:(9007199254741999n-BigInt(index)).toString(),requestId:(9007199254742999n-BigInt(index)).toString(),isRead:true}));const cursor=items[29].notificationId;const deferred=Promise.withResolvers<Response>();const fetch=vi.spyOn(globalThis,'fetch').mockImplementation(async url=>String(url).includes('beforeId=')?deferred.promise:json(result(items,'0',cursor)))
    view(scope,<OrganizationInbox/>);await screen.findByText('0 sin leer');fireEvent.click(screen.getByRole('button',{name:'Notificaciones'}));expect(await screen.findByText(`Solicitud ${items[0].requestId}`,{exact:true})).toBeVisible();fireEvent.click(screen.getByRole('button',{name:'Siguientes'}));await waitFor(()=>expect(fetch.mock.calls.some(([url])=>String(url).includes(`beforeId=${cursor}`))).toBe(true));expect(screen.queryByText(`Solicitud ${items[0].requestId}`,{exact:true})).not.toBeInTheDocument();deferred.resolve(json(result([{...entry,isRead:true}],'0')));expect(await screen.findByText(`Solicitud ${requestId}`,{exact:true})).toBeVisible();expect(screen.getByText('Página 2')).toBeVisible()
  })
  it('failed mark preserves unread state and displays stable localized error, not raw server text',async()=>{
    const {scope}=fixture();vi.spyOn(globalThis,'fetch').mockImplementation(async(_url,init)=>init?.method==='PUT'?json({code:'NOTIFICATION_NOT_FOUND',detail:'private stack'},404):json(result([entry])));view(scope,<OrganizationInbox/>);await screen.findByText('1 sin leer');fireEvent.click(screen.getByRole('button',{name:'Notificaciones'}));const button=await screen.findByRole('button',{name:`Marcar notificación ${firstId} como leída`});await waitFor(()=>expect(button).toBeEnabled());fireEvent.click(button);expect(await screen.findByText('La notificación no está disponible.')).toHaveAttribute('data-feedback-tone','destructive');expect(screen.getByText('Sin leer',{exact:true})).toHaveAttribute('data-status-tone','info');expect(screen.queryByText('private stack')).not.toBeInTheDocument()
  })
})
