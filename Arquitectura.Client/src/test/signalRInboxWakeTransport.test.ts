import {afterEach,beforeEach,describe,expect,it,vi} from 'vitest'
import {HttpTransportType,LogLevel,type IHttpConnectionOptions,type IRetryPolicy} from '@microsoft/signalr'
import {signalRInboxWakeTransport} from '@/components/notifications/signalRInboxWakeTransport'
import type {OrganizationScope} from '@/components/organizations/organizationScope'
import {parseOrganizationId} from '@/services/organizationsApi'
import * as auth from '@/stores/authStore'

const simulated=vi.hoisted(()=>{
  const state:{url?:string;options?:unknown;logger?:unknown;policy?:unknown;wake?:(...args:unknown[])=>void;reconnecting?:()=>void;reconnected?:()=>void;close?:()=>void}={}
  const connection={
    start:vi.fn<()=>Promise<void>>(),stop:vi.fn<()=>Promise<void>>(),invoke:vi.fn<(method:string,orgId:string)=>Promise<unknown>>(),
    on:vi.fn((_method:string,handler:(...args:unknown[])=>void)=>{state.wake=handler}),off:vi.fn(),
    onreconnecting:vi.fn((handler:()=>void)=>{state.reconnecting=handler}),onreconnected:vi.fn((handler:()=>void)=>{state.reconnected=handler}),onclose:vi.fn((handler:()=>void)=>{state.close=handler}),
  }
  return {state,connection}
})
vi.mock('@microsoft/signalr',async importOriginal=>{
  const real=await importOriginal<typeof import('@microsoft/signalr')>()
  class Builder {
    withUrl(url:string,options:unknown){simulated.state.url=url;simulated.state.options=options;return this}
    configureLogging(logger:unknown){simulated.state.logger=logger;return this}
    withAutomaticReconnect(policy:unknown){simulated.state.policy=policy;return this}
    build(){return simulated.connection}
  }
  return {...real,HubConnectionBuilder:Builder}
})
const north=parseOrganizationId('9007199254740993')!;const south=parseOrganizationId('9007199254740994')!
function login(token='fixture-access'){
  auth.useAuthStore.getState().login({user:{id:7,email:'fixture@example.invalid',firstName:'Fixture',lastName:'User'},accessToken:token,refreshToken:'fixture-refresh',expiresAt:new Date(Date.now()+3600000).toISOString()})
}
function fixture(organizationId=north){
  const controller=new AbortController();const epoch=auth.useAuthStore.getState().sessionEpoch
  const scope:OrganizationScope={organizationId,userId:7,sessionEpoch:epoch,revision:1,permissions:['notifications.read.own','requests.read.own'],signal:controller.signal,isCurrent:()=>!controller.signal.aborted&&auth.isCurrentSession(epoch),assertCurrent:()=>{if(!scope.isCurrent())throw new DOMException('Scope changed','AbortError')},invalidateAccess:vi.fn(()=>controller.abort())}
  const handlers={onHint:vi.fn(),onReady:vi.fn(),onDisconnected:vi.fn()}
  return{scope,controller,handlers}
}
function options(){return simulated.state.options as IHttpConnectionOptions}
function retryPolicy(){return simulated.state.policy as IRetryPolicy}
beforeEach(()=>{
  vi.clearAllMocks();login();simulated.connection.start.mockResolvedValue(undefined);simulated.connection.stop.mockResolvedValue(undefined);simulated.connection.invoke.mockResolvedValue({ok:true,code:null})
})
afterEach(()=>{vi.restoreAllMocks();auth.useAuthStore.getState().logout()})

describe('official SignalR adapter configuration and lease',()=>{
  it('pins LongPolling without credentials/query bearer/logging and uses current session token',async()=>{
    const {scope,controller,handlers}=fixture();const connection=signalRInboxWakeTransport.create(scope,controller.signal,handlers)
    await connection.start()
    expect(simulated.state.url).toMatch(/\/api\/organizations\/notifications-hub$/)
    expect(simulated.state.url).not.toContain('access_token');expect(options()).toMatchObject({transport:HttpTransportType.LongPolling,skipNegotiation:false,withCredentials:false,logMessageContent:false,logger:LogLevel.None});expect(simulated.state.logger).toBe(LogLevel.None)
    expect(await options().accessTokenFactory?.()).toBe('fixture-access')
    const policy=retryPolicy();expect([0,1,2,3,4].map(previousRetryCount=>policy.nextRetryDelayInMilliseconds({previousRetryCount,elapsedMilliseconds:0,retryReason:new Error('fixture')}))).toEqual([0,2000,10000,30000,null])
    expect(simulated.connection.invoke).toHaveBeenCalledWith('Subscribe',north);expect(handlers.onReady).toHaveBeenCalledTimes(1)
    simulated.state.wake?.({payload:'not a wake'});expect(handlers.onHint).not.toHaveBeenCalled();simulated.state.wake?.();expect(handlers.onHint).toHaveBeenCalledWith()
    await connection.stop();await connection.stop();expect(simulated.connection.stop).toHaveBeenCalledTimes(1);expect(simulated.connection.off).toHaveBeenCalledWith('InboxChanged',expect.any(Function))
  })
  it('explicitly subscribes again after reconnect and does not resurrect an aborted scope',async()=>{
    const {scope,controller,handlers}=fixture();const connection=signalRInboxWakeTransport.create(scope,controller.signal,handlers);await connection.start()
    simulated.state.reconnecting?.();expect(handlers.onDisconnected).toHaveBeenCalledTimes(1);simulated.state.reconnected?.();await vi.waitFor(()=>expect(handlers.onReady).toHaveBeenCalledTimes(2));expect(simulated.connection.invoke).toHaveBeenCalledTimes(2)
    controller.abort();expect(await options().accessTokenFactory?.()).toBe('');expect(retryPolicy().nextRetryDelayInMilliseconds({previousRetryCount:0,elapsedMilliseconds:0,retryReason:new Error('fixture')})).toBeNull()
    simulated.state.reconnected?.();simulated.state.wake?.();await connection.stop();expect(simulated.connection.invoke).toHaveBeenCalledTimes(2);expect(handlers.onHint).not.toHaveBeenCalled();expect(simulated.connection.stop).toHaveBeenCalledTimes(1)
  })
  it('an expected rejected subscription falls back without throwing or ready state',async()=>{
    simulated.connection.invoke.mockResolvedValueOnce({ok:false,code:'ORGANIZATION_FORBIDDEN'});const {scope,controller,handlers}=fixture();const connection=signalRInboxWakeTransport.create(scope,controller.signal,handlers)
    await expect(connection.start()).resolves.toBeUndefined();expect(handlers.onReady).not.toHaveBeenCalled();expect(handlers.onDisconnected).toHaveBeenCalledTimes(1);expect(simulated.connection.stop).toHaveBeenCalledTimes(1)
  })
  it('does not start a transport if the lease closes while the lazy runtime is loading',async()=>{
    const {scope,controller,handlers}=fixture();const connection=signalRInboxWakeTransport.create(scope,controller.signal,handlers)
    const started=connection.start();controller.abort();await connection.stop();await started
    expect(simulated.connection.start).not.toHaveBeenCalled();expect(simulated.connection.invoke).not.toHaveBeenCalled();expect(handlers.onReady).not.toHaveBeenCalled()
  })
  it('does not send a bearer resolved after scope loss, and recreating a current scope keeps the signed session',async()=>{
    const {scope,controller,handlers}=fixture();const connection=signalRInboxWakeTransport.create(scope,controller.signal,handlers);await connection.start()
    const deferred=Promise.withResolvers<string|null>();const token=vi.spyOn(auth,'getValidAccessToken').mockReturnValueOnce(deferred.promise)
    const previousFactory=options().accessTokenFactory!;const pending=previousFactory();controller.abort();deferred.resolve('late-fixture');expect(await pending).toBe('');await connection.stop();token.mockRestore()
    const next=fixture(south);const recreated=signalRInboxWakeTransport.create(next.scope,next.controller.signal,next.handlers);await recreated.start();expect(await options().accessTokenFactory?.()).toBe('fixture-access');expect(simulated.connection.invoke).toHaveBeenCalledWith('Subscribe',south)
    login('new-session-fixture');expect(await options().accessTokenFactory?.()).toBe('');await recreated.stop()
  })
})
