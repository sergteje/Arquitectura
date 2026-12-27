import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { HistoryPager } from '@/shared/components/HistoryPager'
import { InlineFeedback, StatusBadge } from '@/shared/ui/operationalFeedback'
import { requestStateTone } from './requestStateTone'
import { organizationQueryKey,useOrganizationScope } from '@/components/organizations/organizationScope'
import { t,useUiLocale } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { getWorkflowHistory,WORKFLOW_HISTORY_PAGE_SIZE,WORKFLOW_HISTORY_MAX_PAGE } from '@/services/labRequestWorkflowApi'

/** A bounded timeline of the actual authorized audit projection, never synthesized from UI state. */
export function LabRequestWorkflowHistory({requestId}:{requestId:string}){
  const locale=useUiLocale();const scope=useOrganizationScope();const [page,setPage]=useState(1)
  const query=useQuery({queryKey:organizationQueryKey(scope,['lab-requests','history',requestId,page,WORKFLOW_HISTORY_PAGE_SIZE],locale),queryFn:({signal})=>getWorkflowHistory(scope,requestId,page,WORKFLOW_HISTORY_PAGE_SIZE,signal),retry:false,staleTime:0,refetchOnMount:'always',refetchOnWindowFocus:'always',refetchOnReconnect:'always'})
  const history=!query.isError&&!query.isFetching&&query.data?.ok?query.data.value:null
  const error=query.data?.ok===false?query.data.error:undefined
  const date=new Intl.DateTimeFormat(locale,{dateStyle:'medium',timeStyle:'short'})
  return <section aria-label={t('workflow.history.title')} className="min-w-0 space-y-3 rounded-lg border border-border bg-card p-4">
    <h4 className="text-base font-semibold">{t('workflow.history.title')}</h4>
    {query.isFetching && <InlineFeedback tone="info" role="status">{t('workflow.history.loading')}</InlineFeedback>}
    {(query.isError || error) && <InlineFeedback tone="destructive" role="alert">{problemMessage(error,t('workflow.history.failed'))}</InlineFeedback>}
    {history && <>
      {history.items.length === 0
        ? <p className="py-2 text-sm text-muted-foreground">{t('workflow.history.empty')}</p>
        : <ol className="ml-2 space-y-3 border-l border-border" aria-label={t('workflow.history.entries')}>
          {history.items.map((item,index) => <li className="relative min-w-0 space-y-1 pb-2 pl-4" key={`${item.occurredAtUtc}-${item.action}-${index}`}>
            <span aria-hidden="true" className="absolute -left-1.5 top-1.5 size-3 rounded-full border-2 border-card bg-primary"/>
            <div className="flex min-w-0 flex-wrap items-baseline justify-between gap-x-3 gap-y-1">
              <p className="text-sm font-semibold">{t(`workflow.history.action.${item.action}`)}</p>
              <time className="text-xs tabular-nums text-muted-foreground" dateTime={item.occurredAtUtc}>{date.format(new Date(item.occurredAtUtc))}</time>
            </div>
            <StatusBadge tone={requestStateTone[item.state]}>{item.previousState === null
              ? t(`labRequests.${item.state}`)
              : t('workflow.history.transition',{previous:t(`labRequests.${item.previousState}`),current:t(`labRequests.${item.state}`)})}</StatusBadge>
          </li>)}
        </ol>}
      <HistoryPager label={t('workflow.history.title')} page={page} totalCount={history.totalCount}
        pageSize={WORKFLOW_HISTORY_PAGE_SIZE} maxPage={WORKFLOW_HISTORY_MAX_PAGE}
        onPageChange={next=>{if(scope.isCurrent())setPage(next)}}/>
    </>}
    {query.isError || error ? <Button type="button" variant="outline" size="sm" disabled={query.isFetching} onClick={()=>void query.refetch()}>{t('labRequests.reload')}</Button> : null}
  </section>
}
