import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { organizationQueryKey,useOrganizationScope } from '@/components/organizations/organizationScope'
import { t,useUiLocale } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { getWorkflowHistory,WORKFLOW_HISTORY_PAGE_SIZE } from '@/services/labRequestWorkflowApi'

/** A bounded timeline of the actual authorized audit projection, never synthesized from UI state. */
export function LabRequestWorkflowHistory({requestId}:{requestId:string}){
  const locale=useUiLocale();const scope=useOrganizationScope();const [page,setPage]=useState(1)
  const query=useQuery({queryKey:organizationQueryKey(scope,['lab-requests','history',requestId,page,WORKFLOW_HISTORY_PAGE_SIZE],locale),queryFn:({signal})=>getWorkflowHistory(scope,requestId,page,WORKFLOW_HISTORY_PAGE_SIZE,signal),retry:false,staleTime:0,refetchOnMount:'always',refetchOnWindowFocus:'always',refetchOnReconnect:'always'})
  const history=!query.isError&&!query.isFetching&&query.data?.ok?query.data.value:null
  const error=query.data?.ok===false?query.data.error:undefined
  const date=new Intl.DateTimeFormat(locale,{dateStyle:'medium',timeStyle:'short'})
  const number=new Intl.NumberFormat(locale)
  return <section aria-label={t('workflow.history.title')} className="space-y-2 border rounded p-3">
    <h4 className="font-medium">{t('workflow.history.title')}</h4>
    {query.isFetching&&<p role="status" className="text-sm">{t('workflow.history.loading')}</p>}
    {(query.isError||error)&&<p role="alert" className="text-sm text-destructive">{problemMessage(error,t('workflow.history.failed'))}</p>}
    {history&&<>
      {history.items.length===0?<p className="text-sm text-muted-foreground">{t('workflow.history.empty')}</p>:<ol className="divide-y" aria-label={t('workflow.history.entries')}>
        {history.items.map((item,index)=><li className="py-2 space-y-1" key={`${item.occurredAtUtc}-${item.action}-${index}`}>
          <p className="font-medium text-sm">{t(`workflow.history.action.${item.action}`)}</p>
          <p className="text-sm">{item.previousState===null?t(`labRequests.${item.state}`):t('workflow.history.transition',{previous:t(`labRequests.${item.previousState}`),current:t(`labRequests.${item.state}`)})}</p>
          <time className="text-xs text-muted-foreground" dateTime={item.occurredAtUtc}>{date.format(new Date(item.occurredAtUtc))}</time>
        </li>)}
      </ol>}
      <div className="flex flex-wrap items-center justify-between gap-2 text-sm"><span>{t('workflow.history.page',{page,total:number.format(history.totalCount)})}</span><div className="flex gap-2"><Button type="button" variant="outline" size="sm" disabled={page===1} onClick={()=>setPage(value=>Math.max(1,value-1))}>{t('workflow.history.previous')}</Button><Button type="button" variant="outline" size="sm" disabled={page*WORKFLOW_HISTORY_PAGE_SIZE>=history.totalCount} onClick={()=>setPage(value=>value+1)}>{t('workflow.history.next')}</Button></div></div>
    </>}
    {query.isError||error?<Button type="button" variant="outline" size="sm" disabled={query.isFetching} onClick={()=>void query.refetch()}>{t('labRequests.reload')}</Button>:null}
  </section>
}
