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
import { InlineFeedback, StatusBadge } from '@/shared/ui/operationalFeedback'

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
  return <section aria-label={t('inbox.activity')} className="min-w-0 space-y-4 rounded-lg border border-border bg-card p-4">
    <div className="flex min-w-0 flex-wrap items-center justify-between gap-3">
      <div className="flex min-w-0 flex-wrap items-center gap-2">
        <Button type="button" variant="outline" className="min-h-11 gap-2 sm:min-h-9" aria-expanded={open} aria-controls={open?id:undefined} onClick={toggle}>
          <Bell aria-hidden="true" className="size-4 shrink-0"/>{t('inbox.title')}
        </Button>
        <span role="status" aria-live="polite" className="min-w-0 tabular-nums">
          <StatusBadge tone={count===null||count==='0'?'neutral':'info'}>{count===null?t('inbox.countUnavailable'):t('inbox.unread',{count:formatter.format(BigInt(count))})}</StatusBadge>
        </span>
      </div>
      <Button type="button" variant="outline" size="sm" className="min-h-11 sm:min-h-8" disabled={first.isFetching||(open&&current.isFetching)||busy!==null} onClick={invalidate}>{t('inbox.refresh')}</Button>
    </div>
    {open && <div id={id} className="min-w-0 space-y-3">
      <div className="flex min-w-0 flex-wrap items-center justify-between gap-2">
        <p className="min-w-0 text-sm text-muted-foreground">{t('inbox.description')}</p>
        <StatusBadge tone={connected?'success':'neutral'}>{t(connected?'inbox.live':'inbox.polling')}</StatusBadge>
      </div>
      {!page&&!failed && <InlineFeedback tone="info" role="status">{t('inbox.loading')}</InlineFeedback>}
      {failed && <InlineFeedback tone="destructive" role="alert">{problemMessage(failure,t('inbox.loadFailed'))}</InlineFeedback>}
      {page && <>
        {page.items.length===0
          ? <p className="rounded-md border border-dashed border-border px-4 py-6 text-center text-sm text-muted-foreground">{t('inbox.empty')}</p>
          : <ul className="divide-y divide-border rounded-md border border-border" aria-label={t('inbox.entries')}>
            {page.items.map(item => <li key={item.notificationId} data-notification-read={item.isRead}
              className={`grid min-w-0 gap-3 border-l-2 p-3 sm:grid-cols-[minmax(0,1fr)_auto] sm:items-start ${item.isRead?'border-transparent':'border-info bg-info-muted/30'}`}>
              <div className="min-w-0 space-y-1">
                <p className={item.isRead?'font-medium':'font-semibold'}>{t(`inbox.kind.${item.kindCode}`)}</p>
                <p className="break-all text-sm tabular-nums">{t('inbox.request',{id:item.requestId})}</p>
                <time dateTime={item.occurredAtUtc} className="text-xs tabular-nums text-muted-foreground">{dateFormatter.format(new Date(item.occurredAtUtc))}</time>
              </div>
              <div className="flex flex-wrap items-center gap-2 sm:justify-end">
                <StatusBadge tone={item.isRead?'neutral':'info'}>{t(item.isRead?'inbox.read':'inbox.unreadState')}</StatusBadge>
                {!item.isRead && <Button type="button" variant="outline" size="sm" className="min-h-11 sm:min-h-8" disabled={busy!==null||current.isFetching}
                  aria-label={t('inbox.markReadNamed',{id:item.notificationId})} onClick={()=>void mark(item)}>{t('inbox.markRead')}</Button>}
              </div>
            </li>)}
          </ul>}
        <div className="flex min-w-0 flex-wrap items-center justify-between gap-3 border-t border-border pt-3 text-sm">
          <span className="tabular-nums text-muted-foreground">{t('inbox.page',{page:cursors.length})}</span>
          <div className="flex flex-wrap gap-2">
            <Button type="button" variant="outline" size="sm" disabled={cursors.length===1||current.isFetching||busy!==null} onClick={()=>setCursors(values=>values.slice(0,-1))}>{t('inbox.previous')}</Button>
            <Button type="button" variant="outline" size="sm" disabled={page.nextBeforeId===null||current.isFetching||busy!==null} onClick={()=>{if(page.nextBeforeId)setCursors(values=>[...values,page.nextBeforeId])}}>{t('inbox.next')}</Button>
          </div>
        </div>
      </>}
      {notice && <InlineFeedback role={notice.error?'alert':'status'} tone={!notice.error?'success':notice.key==='inbox.markUnconfirmed'?'warning':'destructive'}>{problemMessage(notice.problem,t(notice.key))}</InlineFeedback>}
    </div>}
  </section>
}
