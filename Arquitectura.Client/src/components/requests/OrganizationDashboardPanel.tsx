import { useId, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { TextField } from '@/components/ui/fields'
import { DataGrid,useGridData } from '@/components/data-grid'
import { createRendererRegistry,EnumRenderer } from '@/components/data-grid/renderers'
import { organizationQueryKey,useOrganizationScope } from '@/components/organizations/organizationScope'
import { t,useUiLocale } from '@/lib/uiText'
import { canReadDashboard,dashboardFilters,dashboardQuery,dashboardStates,parseDashboardCounts,validDashboardPeriod,type DashboardPeriod } from '@/services/labRequestDashboardApi'
import { canReadJobs,organizationJobsApi } from '@/services/organizationJobsApi'
import { parsePositiveBigintText } from '@/services/organizationsApi'
import type { LabRequestState } from '@/services/labRequestsApi'

const empty:DashboardPeriod={start:'',end:''}
const renderers=createRendererRegistry().registerColumn('State',EnumRenderer)
type Detail={kind:'created'|'updated';state?:LabRequestState;period:DashboardPeriod;revision:number}
export function OrganizationDashboardPanel({onOpenRequest}:{onOpenRequest?:(id:string)=>void}){
  const scope=useOrganizationScope()
  return canReadDashboard(scope.permissions)?<Dashboard onOpenRequest={onOpenRequest}/>:null
}
function Dashboard({onOpenRequest}:{onOpenRequest?:(id:string)=>void}){
  const scope=useOrganizationScope(),locale=useUiLocale()
  const [draft,setDraft]=useState<DashboardPeriod>(empty),[period,setPeriod]=useState<DashboardPeriod>(empty)
  const [invalid,setInvalid]=useState(false),[detail,setDetail]=useState<Detail|null>(null)
  const periodErrorId=useId()
  const countsQuery=useGridData('LabRequests',dashboardQuery(period),{retry:false,staleTime:0})
  const activityQuery=useGridData('LabRequests',dashboardQuery(period,true),{retry:false,staleTime:0})
  const jobsQuery=useQuery({queryKey:organizationQueryKey(scope,['dashboard-jobs'],locale),enabled:canReadJobs(scope.permissions),queryFn:({signal})=>organizationJobsApi.list(scope,1,1,signal),retry:false,staleTime:0})
  const counts=countsQuery.data&&!countsQuery.isFetching&&!countsQuery.isError?parseDashboardCounts(countsQuery.data):null
  const activity=activityQuery.data&&!activityQuery.isFetching&&!activityQuery.isError&&Number.isSafeInteger(activityQuery.data.totalCount)&&activityQuery.data.totalCount>=0?activityQuery.data.totalCount:null
  const jobs=!jobsQuery.isFetching&&!jobsQuery.isError&&jobsQuery.data?.ok?jobsQuery.data.value.totalCount:null
  const fmt=new Intl.NumberFormat(locale)
  function showDetail(kind:Detail['kind'],state?:LabRequestState){if(scope.isCurrent())setDetail(previous=>({kind,state,period,revision:(previous?.revision??0)+1}))}
  function refresh(){void countsQuery.refetch();void activityQuery.refetch();if(canReadJobs(scope.permissions))void jobsQuery.refetch()}
  return <section aria-label={t('dashboard.title')} className="min-w-0 space-y-4">
    <header className="flex min-w-0 flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
      <div className="min-w-0 space-y-1">
        <h3 className="text-xl font-semibold tracking-tight">{t('dashboard.title')}</h3>
        <p className="text-sm text-muted-foreground">{t('dashboard.scope')}</p>
      </div>
      <Button type="button" variant="outline" className="h-auto min-h-11 w-full whitespace-normal sm:min-h-9 sm:w-auto" onClick={refresh}>{t('dashboard.refresh')}</Button>
    </header>
    <form className="grid min-w-0 gap-3 rounded-xl border bg-card p-4 sm:grid-cols-2 lg:grid-cols-[minmax(0,1fr)_minmax(0,1fr)_auto] lg:items-end"
      onSubmit={event=>{event.preventDefault();if(!validDashboardPeriod(draft)){setInvalid(true);return}setInvalid(false);setPeriod(draft);setDetail(null);if(draft===period)refresh()}}>
      <TextField type="date" label={t('dashboard.start')} fieldClassName="min-w-0" value={draft.start}
        aria-invalid={invalid} aria-describedby={invalid ? periodErrorId : undefined} onChange={event=>setDraft({...draft,start:event.target.value})}/>
      <TextField type="date" label={t('dashboard.end')} fieldClassName="min-w-0" value={draft.end}
        aria-invalid={invalid} aria-describedby={invalid ? periodErrorId : undefined} onChange={event=>setDraft({...draft,end:event.target.value})}/>
      <Button type="submit" className="h-auto min-h-11 w-full whitespace-normal sm:col-span-2 lg:col-span-1 lg:min-h-9">{t('dashboard.apply')}</Button>
    </form>
    {invalid&&<p id={periodErrorId} role="alert" className="rounded-lg bg-destructive-muted p-3 text-sm text-destructive">{t('dashboard.invalid')}</p>}
    {(countsQuery.isFetching||activityQuery.isFetching)&&<p role="status" className="rounded-lg bg-info-muted p-3 text-sm text-info">{t('dashboard.loading')}</p>}
    {(countsQuery.isError||activityQuery.isError||(!countsQuery.isFetching&&countsQuery.data&&!counts))&&<p role="alert" className="rounded-lg bg-destructive-muted p-3 text-sm text-destructive">{t('dashboard.error')}</p>}
    <div className="grid min-w-0 gap-3 sm:grid-cols-2 xl:grid-cols-4">
      {counts&&<><Metric label={t('dashboard.total')} value={fmt.format(counts.total)} onClick={()=>showDetail('created')}/><Metric label={t('dashboard.pending')} value={fmt.format(counts.byState.submitted)} onClick={()=>showDetail('created','submitted')}/></>}
      {activity!==null&&<Metric label={t('dashboard.activity')} value={fmt.format(activity)} onClick={()=>showDetail('updated')}/>}
      {canReadJobs(scope.permissions)&&jobs!==null&&<Metric label={t('dashboard.jobs')} value={fmt.format(jobs)}/>}
    </div>
    {counts&&<section className="min-w-0 space-y-3 rounded-xl border bg-card p-4" aria-label={t('dashboard.state')}>
      <h4 className="font-semibold">{t('dashboard.state')}</h4>
      {counts.total===0&&<p className="rounded-lg bg-muted p-3 text-sm text-muted-foreground">{t('dashboard.empty')}</p>}
      <div className="grid min-w-0 gap-2 md:grid-cols-2">
        {dashboardStates.map(state=><button type="button" key={state}
          className="min-h-11 min-w-0 rounded-lg border border-input bg-background p-3 text-left text-sm hover:bg-accent hover:text-accent-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background"
          onClick={()=>showDetail('created',state)}>
          <span className="flex min-w-0 justify-between gap-2"><span className="min-w-0 break-words">{t(`labRequests.${state}`)}</span><span className="shrink-0 font-semibold tabular-nums">{fmt.format(counts.byState[state])}</span></span>
          <span aria-hidden className="mt-2 block h-2 rounded-full bg-muted"><span className="block h-2 rounded-full bg-primary" style={{width:counts.total?100*counts.byState[state]/counts.total+'%':'0%'}}/></span>
        </button>)}
      </div>
    </section>}
    {detail&&<section aria-label={t('dashboard.detail')} className="min-w-0 space-y-3 rounded-xl border bg-card p-3 sm:p-4">
      <header className="flex min-w-0 flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
        <h4 className="min-w-0 break-words font-semibold">{t('dashboard.detail')}{detail.state?' · '+t(`labRequests.${detail.state}`):''}</h4>
        <Button type="button" variant="outline" className="h-auto min-h-11 w-full whitespace-normal sm:min-h-9 sm:w-auto" onClick={()=>setDetail(null)}>{t('dashboard.closeDetail')}</Button>
      </header>
      <DataGrid key={detail.revision} tableKey="LabRequests" rowIdKey="Id" renderers={renderers} persistence={false} showViews={false} initialQuery={{filters:dashboardFilters(detail.period,detail.state,detail.kind==='updated'?'UpdatedAt':'CreatedAt'),groupBy:[],page:1}}
        onRowActivate={row=>{const id=parsePositiveBigintText(row.Id);if(id&&scope.isCurrent())onOpenRequest?.(id)}} rowActions={row=>{const id=parsePositiveBigintText(row.Id);return id&&onOpenRequest?<Button type="button" variant="outline" size="sm" onClick={()=>onOpenRequest(id)}>{t('labRequests.open',{id})}</Button>:null}}/>
    </section>}
  </section>
}
function Metric({label,value,onClick}:{label:string;value:string;onClick?:()=>void}){
  return <Card className="flex min-w-0 flex-col gap-3 p-4 shadow-none">
    <p className="min-w-0 break-words text-sm leading-5 text-muted-foreground sm:min-h-10">{label}</p>
    <p className="min-w-0 break-words text-3xl font-semibold tracking-tight tabular-nums">{value}</p>
    {onClick&&<Button type="button" variant="outline" className="mt-auto h-auto min-h-11 w-full whitespace-normal sm:min-h-9" onClick={onClick}>{t('dashboard.detail')}</Button>}
  </Card>
}
