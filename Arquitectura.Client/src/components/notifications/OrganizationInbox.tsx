import { useEffect,useId,useRef,useState } from 'react'
import { useQuery,useQueryClient } from '@tanstack/react-query'
import { Bell } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { organizationQueryKey,useOrganizationScope } from '@/components/organizations/organizationScope'
import { t,useUiLocale,type UiTextKey } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { canReadInbox,INBOX_PAGE_SIZE,organizationNotificationsApi,type InboxNotification } from '@/services/organizationNotificationsApi'
import type { OrganizationFailure } from '@/services/organizationsApi'
import { inboxFilters } from './inboxQueries'
import { useInboxWake,type InboxWakeTransport } from './useInboxWake'

type Notice={key:UiTextKey;problem?:OrganizationFailure['error'];error:boolean}
interface Props {transport?:InboxWakeTransport}

/** Organization-owned activity never mounts outside the verified scope boundary. */
export function OrganizationInbox({transport}:Props){
  const scope=useOrganizationScope()
  if(!canReadInbox(scope.permissions))return null
  return <Inbox transport={transport}/>
}
function Inbox({transport}:Props){
  const locale=useUiLocale();const scope=useOrganizationScope();const client=useQueryClient();const id=useId()
  const [open,setOpen]=useState(false);const [cursors,setCursors]=useState<(string|null)[]>([null]);const beforeId=cursors[cursors.length-1]??null
  const [busy,setBusy]=useState<string|null>(null);const [notice,setNotice]=useState<Notice|null>(null);const operation=useRef<AbortController|null>(null)
  useEffect(()=>()=>{operation.current?.abort()},[])
  const invalidate=()=>{if(scope.isCurrent())void client.invalidateQueries(inboxFilters(scope)).catch(()=>undefined)}
  const connected=useInboxWake(scope,transport,invalidate)
  // At most two active reads/interval: unread/first page, and the currently viewed older page.
  // The sparse safety refresh while connected also recovers a lost best-effort wake.
  const interval=connected?60_000:30_000
  const queryOptions={retry:false,staleTime:0,refetchOnWindowFocus:'always' as const,refetchOnReconnect:'always' as const,refetchInterval:interval,refetchIntervalInBackground:false}
  const first=useQuery({queryKey:organizationQueryKey(scope,['inbox','page',null,INBOX_PAGE_SIZE],locale),queryFn:({signal})=>organizationNotificationsApi.list(scope,null,INBOX_PAGE_SIZE,signal),...queryOptions})
  const older=useQuery({queryKey:organizationQueryKey(scope,['inbox','page',beforeId??'inactive',INBOX_PAGE_SIZE],locale),queryFn:({signal})=>organizationNotificationsApi.list(scope,beforeId,INBOX_PAGE_SIZE,signal),enabled:open&&beforeId!==null,...queryOptions})
  const current=beforeId===null?first:older
  const count=!first.isError&&first.data?.ok?first.data.value.unreadCount:null
  const page=count!==null&&!current.isError&&current.data?.ok?current.data.value:null
  const failure=first.data?.ok===false?first.data.error:current.data?.ok===false?current.data.error:undefined
  const failed=first.isError||current.isError||Boolean(failure)
  const formatter=new Intl.NumberFormat(locale)
  const dateFormatter=new Intl.DateTimeFormat(locale,{dateStyle:'medium',timeStyle:'short'})
  function toggle(){
    if(open){setOpen(false);setCursors([null])}
    else{setOpen(true);setNotice(null);invalidate()}
  }
  async function mark(item:InboxNotification){
    if(operation.current||!scope.isCurrent()||item.isRead||!page?.items.some(value=>value.notificationId===item.notificationId&&!value.isRead))return
    const controller=new AbortController();operation.current=controller;setBusy(item.notificationId);setNotice(null)
    try{
      const result=await organizationNotificationsApi.markRead(scope,item.notificationId,controller.signal)
      if(!scope.isCurrent()||controller.signal.aborted)return
      if(result.ok)setNotice({key:'inbox.marked',error:false})
      else if(result.error.kind==='invalidResponse'||(result.error.status??0)>=500)setNotice({key:'inbox.markUnconfirmed',error:true})
      else setNotice({key:'inbox.markFailed',problem:result.error,error:true})
    }catch{if(scope.isCurrent()&&!controller.signal.aborted)setNotice({key:'inbox.markUnconfirmed',error:true})}
    finally{
      if(operation.current===controller){
        try{if(scope.isCurrent()&&!controller.signal.aborted)await client.invalidateQueries(inboxFilters(scope))}
        catch{if(scope.isCurrent()&&!controller.signal.aborted)setNotice({key:'inbox.markUnconfirmed',error:true})}
        finally{operation.current=null;if(scope.isCurrent()&&!controller.signal.aborted)setBusy(null)}
      }
    }
  }
  return <section aria-label={t('inbox.activity')} className="space-y-3 rounded border p-3">
    <div className="flex flex-wrap items-center justify-between gap-2">
      <Button type="button" variant="outline" aria-expanded={open} aria-controls={open?id:undefined} onClick={toggle}><Bell aria-hidden="true" className="w-4 h-4 mr-2"/>{t('inbox.title')}</Button>
      <span role="status" aria-live="polite" className="text-sm font-medium">{count===null?t('inbox.countUnavailable'):t('inbox.unread',{count:formatter.format(BigInt(count))})}</span>
      <Button type="button" variant="outline" size="sm" disabled={first.isFetching||(open&&current.isFetching)||busy!==null} onClick={invalidate}>{t('inbox.refresh')}</Button>
    </div>
    {open&&<div id={id} className="space-y-3">
      <p className="text-sm text-muted-foreground">{t('inbox.description')}</p>
      <p className="text-xs text-muted-foreground">{t(connected?'inbox.live':'inbox.polling')}</p>
      {!page&&!failed&&<p role="status">{t('inbox.loading')}</p>}
      {failed&&<p role="alert" className="text-sm text-destructive">{problemMessage(failure,t('inbox.loadFailed'))}</p>}
      {page&&<>
        {page.items.length===0?<p className="text-sm text-muted-foreground">{t('inbox.empty')}</p>:<ul className="divide-y rounded border" aria-label={t('inbox.entries')}>
          {page.items.map(item=><li key={item.notificationId} className="flex flex-wrap items-start justify-between gap-2 p-3">
            <div className="space-y-1 min-w-0"><p className={!item.isRead?'font-semibold':'font-medium'}>{t(`inbox.kind.${item.kindCode}`)}</p><p className="text-sm break-all">{t('inbox.request',{id:item.requestId})}</p><time dateTime={item.occurredAtUtc} className="text-xs text-muted-foreground">{dateFormatter.format(new Date(item.occurredAtUtc))}</time></div>
            <div className="flex items-center gap-2"><span className="text-xs text-muted-foreground">{t(item.isRead?'inbox.read':'inbox.unreadState')}</span>{!item.isRead&&<Button type="button" variant="outline" size="sm" disabled={busy!==null||current.isFetching} aria-label={t('inbox.markReadNamed',{id:item.notificationId})} onClick={()=>void mark(item)}>{t('inbox.markRead')}</Button>}</div>
          </li>)}
        </ul>}
        <div className="flex flex-wrap items-center justify-between gap-2 text-sm"><span>{t('inbox.page',{page:cursors.length})}</span><div className="flex gap-2"><Button type="button" variant="outline" size="sm" disabled={cursors.length===1||current.isFetching||busy!==null} onClick={()=>setCursors(values=>values.slice(0,-1))}>{t('inbox.previous')}</Button><Button type="button" variant="outline" size="sm" disabled={page.nextBeforeId===null||current.isFetching||busy!==null} onClick={()=>{if(page.nextBeforeId)setCursors(values=>[...values,page.nextBeforeId])}}>{t('inbox.next')}</Button></div></div>
      </>}
      {notice&&<p role={notice.error?'alert':'status'} className="text-sm">{problemMessage(notice.problem,t(notice.key))}</p>}
    </div>}
  </section>
}
