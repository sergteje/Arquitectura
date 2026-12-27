import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { HistoryPager } from '@/shared/components/HistoryPager'
import { TextField, SelectField } from '@/components/ui/fields'
import { TableHeader, TableBody, TableRow, TableHead, TableCell } from '@/components/ui/table'
import { InlineFeedback, StatusBadge } from '@/shared/ui/operationalFeedback'
import { requestStateTone } from './requestStateTone'
import { organizationQueryKey,useOrganizationScope } from '@/components/organizations/organizationScope'
import { t,useUiLocale } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { auditActions,auditPageSize,auditMaxPage,canReadRequestAudit,listRequestAudit,validAuditFilter,type AuditFilter } from '@/services/labRequestAuditApi'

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
  return <section className="min-w-0 space-y-4 rounded-lg border border-border bg-card p-4" aria-label={t('audit.title')}>
    <h3 className="text-base font-semibold">{t('audit.title')}</h3>
    <form className="grid min-w-0 gap-3 md:grid-cols-2 xl:grid-cols-[minmax(0,1.3fr)_minmax(0,1fr)_minmax(0,1fr)_auto] xl:items-end"
      onSubmit={event=>{event.preventDefault();if(!validAuditFilter(draft)){setInvalid(true);return}setInvalid(false);setFilter(draft);setPage(1);if(draft===filter&&page===1)void query.refetch()}}>
      <TextField fieldClassName="min-w-0" label={t('audit.requestFilter')} value={draft.requestId} inputMode="numeric" maxLength={19}
        onChange={event=>setDraft({...draft,requestId:event.target.value})}/>
      <TextField fieldClassName="min-w-0" label={t('audit.actorFilter')} value={draft.actorId} inputMode="numeric" maxLength={10}
        onChange={event=>setDraft({...draft,actorId:event.target.value})}/>
      <SelectField fieldClassName="min-w-0" label={t('audit.action')} aria-label={t('audit.action')}
        value={draft.action} onChange={event=>setDraft({...draft,action:event.target.value as AuditFilter['action']})}>
        <option value="">{t('audit.all')}</option>
        {auditActions.map(action=><option key={action} value={action}>{t(`workflow.history.action.${action}`)}</option>)}
      </SelectField>
      <Button className="min-h-11 self-end md:justify-self-start xl:justify-self-end sm:min-h-9" type="submit">{t('audit.apply')}</Button>
    </form>
    {invalid && <InlineFeedback tone="destructive" role="alert">{t('audit.invalid')}</InlineFeedback>}
    {query.isFetching && <InlineFeedback tone="info" role="status">{t('workflow.history.loading')}</InlineFeedback>}
    {(error || query.isError) && <InlineFeedback tone="destructive" role="alert">{problemMessage(error,t('audit.error'))}</InlineFeedback>}
    {result && <>
      {result.items.length === 0
        ? <p className="rounded-md border border-dashed border-border px-4 py-6 text-center text-sm text-muted-foreground">{t('audit.empty')}</p>
        : <div role="group" aria-label={t('audit.title')} tabIndex={0}
          className="max-w-full overflow-x-auto rounded-md border border-border focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-2">
          <table className="min-w-[42rem] w-full text-left text-sm">
            <TableHeader className="bg-muted">
              <TableRow>{(['request','actor','action','before','after'] as const).map(col=><TableHead key={col} scope="col" className="px-3">{t(`audit.${col}`)}</TableHead>)}</TableRow>
            </TableHeader>
            <TableBody>{result.items.map(item => <TableRow key={item.auditId}>
              <TableCell className="whitespace-nowrap px-3 py-3 align-top font-mono">{item.requestId}</TableCell>
              <TableCell className="px-3 py-3 align-top tabular-nums">{item.actorUserId}</TableCell>
              <TableCell className="px-3 py-3 align-top">
                <p className="font-medium">{t(`workflow.history.action.${item.action}`)}</p>
                <time className="mt-1 block whitespace-nowrap text-xs tabular-nums text-muted-foreground" dateTime={item.occurredAtUtc}>{date.format(new Date(item.occurredAtUtc))}</time>
              </TableCell>
              <TableCell className="space-y-1 px-3 py-3 align-top">
                {item.previousState === null ? <StatusBadge tone="neutral">{t('audit.absent')}</StatusBadge>
                  : <StatusBadge tone={requestStateTone[item.previousState]}>{t(`labRequests.${item.previousState}`)}</StatusBadge>}
                {item.previousLineCount !== null && <div className="text-xs tabular-nums text-muted-foreground">{t('audit.lines')}: {item.previousLineCount}</div>}
              </TableCell>
              <TableCell className="space-y-1 px-3 py-3 align-top">
                <StatusBadge tone={requestStateTone[item.state]}>{t(`labRequests.${item.state}`)}</StatusBadge>
                <div className="text-xs tabular-nums text-muted-foreground">{t('audit.lines')}: {item.lineCount}</div>
              </TableCell>
            </TableRow>)}</TableBody>
          </table>
        </div>}
      <HistoryPager label={t('audit.title')} page={page} totalCount={result.totalCount} pageSize={auditPageSize}
        maxPage={auditMaxPage} onPageChange={next=>{if(scope.isCurrent())setPage(next)}}/>
    </>}
  </section>
}
