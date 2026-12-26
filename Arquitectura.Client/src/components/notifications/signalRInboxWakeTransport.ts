import type { HubConnection } from '@microsoft/signalr'
import { API_BASE } from '@/lib/constants'
import { getValidAccessToken,isCurrentSession } from '@/stores/authStore'
import type { InboxWakeTransport } from './useInboxWake'

const reconnectDelays=[0,2000,10000,30000] as const
const hubPath='/api/organizations/notifications-hub'
const wakeMethod='InboxChanged'
function subscribed(value:unknown):boolean {
  if(typeof value!=='object'||value===null||Array.isArray(value))return false
  const result=value as {ok?:unknown;code?:unknown}
  return result.ok===true&&result.code===null
}

/** A wake-only connection. Fresh authorization and all notification content remain in REST. */
export const signalRInboxWakeTransport:InboxWakeTransport={
  create(scope,signal,handlers){
    let connection:HubConnection|null=null
    let stopping=false
    let stopPromise:Promise<void>|null=null
    let startPromise:Promise<void>|null=null
    const live=()=>!stopping&&!signal.aborted&&scope.isCurrent()&&isCurrentSession(scope.sessionEpoch)
    const onWake=(...args:unknown[])=>{if(live()&&args.length===0)handlers.onHint()}

    function stop():Promise<void>{
      if(stopPromise)return stopPromise
      stopping=true
      connection?.off(wakeMethod,onWake)
      // The official LongPolling stop aborts active polling and sends its cleanup DELETE.
      // No raw transport error (including URL/id) is retained or logged by our application.
      stopPromise=connection?.stop().catch(()=>undefined)??Promise.resolve()
      return stopPromise
    }
    async function subscribe(){
      if(!live()||!connection){await stop();return}
      const permission=await connection.invoke<unknown>('Subscribe',scope.organizationId)
      if(!live()){await stop();return}
      if(subscribed(permission))handlers.onReady()
      else{
        // Denied/malformed subscriptions are expected fallback outcomes, not exceptions.
        // The independent inbox refetch determines current REST authorization.
        handlers.onDisconnected()
        await stop()
      }
    }
    async function startConnection(){
      if(!live())return
      // Native chunk split: login, global Weather, and scopes with no inbox grant do not
      // load the SignalR runtime. Abort even while the module import is still outstanding.
      const {HubConnectionBuilder,HttpTransportType,LogLevel}=await import('@microsoft/signalr')
      if(!live())return
      connection=new HubConnectionBuilder()
        .withUrl(`${API_BASE}${hubPath}`,{
          transport:HttpTransportType.LongPolling,
          skipNegotiation:false,
          withCredentials:false,
          logMessageContent:false,
          logger:LogLevel.None,
          // SignalR 11 caches the transport token between negotiation/401. The scope is
          // stopped on exit; the server expires authentication and rechecks every REST call.
          accessTokenFactory:async()=>{
            if(!live())return ''
            const token=await getValidAccessToken(scope.sessionEpoch)
            return live()?(token??''):''
          },
        })
        .configureLogging(LogLevel.None)
        .withAutomaticReconnect({nextRetryDelayInMilliseconds:context=>live()?(reconnectDelays[context.previousRetryCount]??null):null})
        // Do not opt in to authentication/stateful refresh on the existing connection;
        // every new connection explicitly re-subscribes under a current lease.
        .build()
      connection.on(wakeMethod,onWake)
      connection.onreconnecting(()=>{if(live())handlers.onDisconnected()})
      connection.onreconnected(()=>{
        if(!live()){void stop();return}
        void subscribe().catch(()=>{if(live())handlers.onDisconnected();void stop()})
      })
      connection.onclose(()=>{if(live())handlers.onDisconnected()})
      await connection.start()
      await subscribe()
    }
    return {
      start(){return startPromise??(startPromise=startConnection())},
      stop,
    }
  },
}
