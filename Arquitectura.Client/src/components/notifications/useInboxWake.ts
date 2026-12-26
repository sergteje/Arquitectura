import { useEffect,useRef,useState } from 'react'
import type { OrganizationScope } from '@/components/organizations/organizationScope'

/** The trusted inbox data is REST only. A transport may send a zero-argument wake, never data. */
export interface InboxWakeHandlers {
  onHint:(...args:unknown[])=>void
  onReady:()=>void
  onDisconnected:()=>void
}
export interface InboxWakeConnection { start:()=>Promise<void>;stop:()=>Promise<void> }
export interface InboxWakeTransport {
  create:(scope:OrganizationScope,signal:AbortSignal,handlers:InboxWakeHandlers)=>InboxWakeConnection
}

/** No token/log/transport dependency in this hook; the approved official client supplies the adapter. */
export function useInboxWake(scope:OrganizationScope,transport:InboxWakeTransport|undefined,invalidate:()=>void){
  const callback=useRef(invalidate)
  useEffect(()=>{callback.current=invalidate},[invalidate])
  const [state,setState]=useState<{scope:OrganizationScope;transport:InboxWakeTransport;ready:boolean}|null>(null)
  useEffect(()=>{
    if(!transport||!scope.isCurrent())return
    const controller=new AbortController();const signal=AbortSignal.any([controller.signal,scope.signal])
    let timer:ReturnType<typeof setTimeout>|null=null;let connection:InboxWakeConnection|undefined;let stopped=false
    const live=()=>!signal.aborted&&scope.isCurrent()
    const schedule=()=>{
      if(!live()||timer!==null)return
      // Coalesce bursts. A wake is a prompt for one independently authorized REST read.
      timer=setTimeout(()=>{timer=null;if(live())callback.current()},500)
    }
    const stop=()=>{
      if(timer!==null){clearTimeout(timer);timer=null}
      if(stopped||!connection)return
      stopped=true
      try{void connection?.stop().catch(()=>undefined)}catch{/* scope is already closed; no raw diagnostics */}
    }
    signal.addEventListener('abort',stop,{once:true})
    const handlers:InboxWakeHandlers={
      onHint:(...args)=>{if(args.length===0)schedule()},
      onReady:()=>{if(live()){setState({scope,transport,ready:true});schedule()}},
      onDisconnected:()=>{if(live()){setState({scope,transport,ready:false});schedule()}},
    }
    try{
      connection=transport.create(scope,signal,handlers)
      if(!live())stop()
      else void connection.start().catch(()=>{handlers.onDisconnected();stop()})
    }catch{handlers.onDisconnected();stop()}
    return()=>{controller.abort();signal.removeEventListener('abort',stop);stop()}
  },[scope,transport])
  return Boolean(transport&&state?.scope===scope&&state.transport===transport&&state.ready&&scope.isCurrent())
}
