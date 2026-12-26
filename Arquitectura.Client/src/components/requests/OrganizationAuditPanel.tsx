import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { organizationQueryKey,useOrganizationScope } from '@/components/organizations/organizationScope'
import { t,useUiLocale } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { auditActions,auditPageSize,canReadRequestAudit,listRequestAudit,validAuditFilter,type AuditFilter } from '@/services/labRequestAuditApi'

const empty:AuditFilter={requestId:'',actorId:'',action:''}
export function OrganizationAuditPanel(){
  const scope=useOrganizationScope()
  return canReadRequestAudit(scope.permissions)?<AuditPanel/>:null
}
function AuditPanel(){
  const locale=useUiLocale();const scope=useOrganizationScope()
  const [draft,setDraft]=useState<AuditFilter>(empty),[filter,setFilter]=useState<AuditFilter>(empty),[page,setPage]=useState(1)
  const [invalid,setInvalid]=useState(false)
  const query=useQuery({queryKey:organizationQueryKey(scope,['lab-requests','audit',filter,page],locale),queryFn:({signal})=>listRequestAudit(scope,filter,page,signal),retry:false,staleTime:0,refetchOnMount:'always',refetchOnWindowFocus:'always',refetchOnReconnect:'always'})
  const result=!query.isFetching&&!query.isError&&query.data?.ok?query.data.value:null
  const error=query.data?.ok===false?query.data.error:undefined
  const date=new Intl.DateTimeFormat(locale,{dateStyle:'medium',timeStyle:'short'})
  return <section className="space-y-3 rounded border p-3" aria-label={t('audit.title')}>
    <h3 className="font-semibold">{t('audit.title')}</h3>
    <form className="flex flex-wrap gap-2 items-end" onSubmit={event=>{event.preventDefault();if(!validAuditFilter(draft)){setInvalid(true);return}setInvalid(false);setFilter(draft);setPage(1);if(draft===filter&&page===1)void query.refetch()}}>
      <label className="grid gap-1 text-sm">{t('audit.requestFilter')}<input className="rounded border bg-background p-2" value={draft.requestId} inputMode="numeric" maxLength={19} onChange={event=>setDraft({...draft,requestId:event.target.value})}/></label>
      <label className="grid gap-1 text-sm">{t('audit.actorFilter')}<input className="rounded border bg-background p-2" value={draft.actorId} inputMode="numeric" maxLength={10} onChange={event=>setDraft({...draft,actorId:event.target.value})}/></label>
      <label className="grid gap-1 text-sm">{t('audit.action')}<select aria-label={t('audit.action')} className="rounded border bg-background p-2" value={draft.action} onChange={event=>setDraft({...draft,action:event.target.value as AuditFilter['action']})}><option value="">{t('audit.all')}</option>{auditActions.map(action=><option key={action} value={action}>{t(`workflow.history.action.${action}`)}</option>)}</select></label>
      <Button type="submit">{t('audit.apply')}</Button>
    </form>
    {invalid&&<p role="alert">{t('audit.invalid')}</p>}
    {query.isFetching&&<p role="status">{t('workflow.history.loading')}</p>}
    {(error||query.isError)&&<p role="alert">{problemMessage(error,t('audit.error'))}</p>}
    {result&&<>{result.items.length===0?<p>{t('audit.empty')}</p>:<div className="overflow-x-auto"><table className="w-full text-sm text-left"><thead><tr>{(['request','actor','action','before','after'] as const).map(col=><th key={col} scope="col" className="p-2">{t(`audit.${col}`)}</th>)}</tr></thead><tbody className="divide-y">{result.items.map(item=><tr key={item.auditId}><td className="p-2 font-mono">{item.requestId}</td><td className="p-2">{item.actorUserId}</td><td className="p-2">{t(`workflow.history.action.${item.action}`)}<br/><time dateTime={item.occurredAtUtc}>{date.format(new Date(item.occurredAtUtc))}</time></td><td className="p-2">{item.previousState===null?t('audit.absent'):t(`labRequests.${item.previousState}`)}{item.previousLineCount!==null&&<div>{t('audit.lines')}: {item.previousLineCount}</div>}</td><td className="p-2">{t(`labRequests.${item.state}`)}<div>{t('audit.lines')}: {item.lineCount}</div></td></tr>)}</tbody></table></div>}
      <div className="flex gap-2 items-center"><Button type="button" variant="outline" disabled={page===1} onClick={()=>setPage(value=>value-1)}>{t('workflow.history.previous')}</Button><span>{t('workflow.history.page',{page,total:result.totalCount})}</span><Button type="button" variant="outline" disabled={page>=1000000||page*auditPageSize>=result.totalCount} onClick={()=>setPage(value=>value+1)}>{t('workflow.history.next')}</Button></div></>}
  </section>
}
