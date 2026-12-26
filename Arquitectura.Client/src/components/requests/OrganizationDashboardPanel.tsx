import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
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
  const countsQuery=useGridData('LabRequests',dashboardQuery(period),{retry:false,staleTime:0})
  const activityQuery=useGridData('LabRequests',dashboardQuery(period,true),{retry:false,staleTime:0})
  const jobsQuery=useQuery({queryKey:organizationQueryKey(scope,['dashboard-jobs'],locale),enabled:canReadJobs(scope.permissions),queryFn:({signal})=>organizationJobsApi.list(scope,1,1,signal),retry:false,staleTime:0})
  const counts=countsQuery.data&&!countsQuery.isFetching&&!countsQuery.isError?parseDashboardCounts(countsQuery.data):null
  const activity=activityQuery.data&&!activityQuery.isFetching&&!activityQuery.isError&&Number.isSafeInteger(activityQuery.data.totalCount)&&activityQuery.data.totalCount>=0?activityQuery.data.totalCount:null
  const jobs=!jobsQuery.isFetching&&!jobsQuery.isError&&jobsQuery.data?.ok?jobsQuery.data.value.totalCount:null
  const fmt=new Intl.NumberFormat(locale)
  function showDetail(kind:Detail['kind'],state?:LabRequestState){if(scope.isCurrent())setDetail(previous=>({kind,state,period,revision:(previous?.revision??0)+1}))}
  function refresh(){void countsQuery.refetch();void activityQuery.refetch();if(canReadJobs(scope.permissions))void jobsQuery.refetch()}
  return <section aria-label={t('dashboard.title')} className="space-y-3 rounded border p-3">
    <div className="flex items-start justify-between gap-2"><div><h3 className="font-semibold">{t('dashboard.title')}</h3><p className="text-sm text-muted-foreground">{t('dashboard.scope')}</p></div><Button type="button" variant="outline" onClick={refresh}>{t('dashboard.refresh')}</Button></div>
    <form className="flex gap-2 flex-wrap items-end" onSubmit={event=>{event.preventDefault();if(!validDashboardPeriod(draft)){setInvalid(true);return}setInvalid(false);setPeriod(draft);setDetail(null);if(draft===period)refresh()}}>
      <label className="grid gap-1 text-sm">{t('dashboard.start')}<input type="date" className="rounded border bg-background p-2" value={draft.start} onChange={event=>setDraft({...draft,start:event.target.value})}/></label>
      <label className="grid gap-1 text-sm">{t('dashboard.end')}<input type="date" className="rounded border bg-background p-2" value={draft.end} onChange={event=>setDraft({...draft,end:event.target.value})}/></label>
      <Button type="submit">{t('dashboard.apply')}</Button>
    </form>
    {invalid&&<p role="alert">{t('dashboard.invalid')}</p>}
    {(countsQuery.isFetching||activityQuery.isFetching)&&<p role="status">{t('workflow.history.loading')}</p>}
    {(countsQuery.isError||activityQuery.isError||(!countsQuery.isFetching&&countsQuery.data&&!counts))&&<p role="alert">{t('dashboard.error')}</p>}
    <div className="grid gap-2 md:grid-cols-2 lg:grid-cols-4">
      {counts&&<><Metric label={t('dashboard.total')} value={fmt.format(counts.total)} onClick={()=>showDetail('created')}/><Metric label={t('dashboard.pending')} value={fmt.format(counts.byState.submitted)} onClick={()=>showDetail('created','submitted')}/></>}
      {activity!==null&&<Metric label={t('dashboard.activity')} value={fmt.format(activity)} onClick={()=>showDetail('updated')}/>}
      {canReadJobs(scope.permissions)&&jobs!==null&&<Metric label={t('dashboard.jobs')} value={fmt.format(jobs)}/>}
    </div>
    {counts&&<div className="space-y-2" aria-label={t('dashboard.state')}>
      {counts.total===0&&<p>{t('dashboard.empty')}</p>}{dashboardStates.map(state=><button type="button" key={state} className="w-full rounded border p-2 text-sm text-left hover:bg-muted focus-visible:ring-2" onClick={()=>showDetail('created',state)}><span className="flex justify-between"><span>{t(`labRequests.${state}`)}</span><span>{fmt.format(counts.byState[state])}</span></span><span aria-hidden className="block h-2 rounded bg-muted mt-2"><span className="block h-2 bg-primary rounded" style={{width:counts.total?100*counts.byState[state]/counts.total+'%':'0%'}}/></span></button>)}
    </div>}
    {detail&&<section aria-label={t('dashboard.detail')} className="space-y-2">
      <div className="flex justify-between gap-2"><h4 className="font-semibold">{t('dashboard.detail')}{detail.state?' · '+t(`labRequests.${detail.state}`):''}</h4><Button type="button" variant="outline" onClick={()=>setDetail(null)}>{t('dashboard.closeDetail')}</Button></div>
      <DataGrid key={detail.revision} tableKey="LabRequests" rowIdKey="Id" renderers={renderers} persistence={false} showViews={false} initialQuery={{filters:dashboardFilters(detail.period,detail.state,detail.kind==='updated'?'UpdatedAt':'CreatedAt'),groupBy:[],page:1}}
        onRowActivate={row=>{const id=parsePositiveBigintText(row.Id);if(id&&scope.isCurrent())onOpenRequest?.(id)}} rowActions={row=>{const id=parsePositiveBigintText(row.Id);return id&&onOpenRequest?<Button type="button" variant="outline" size="sm" onClick={()=>onOpenRequest(id)}>{t('labRequests.open',{id})}</Button>:null}}/>
    </section>}
  </section>
}
function Metric({label,value,onClick}:{label:string;value:string;onClick?:()=>void}){
  return <div className="border rounded p-3"><p className="text-sm text-muted-foreground">{label}</p><p className="text-2xl font-semibold tabular-nums">{value}</p>{onClick&&<Button type="button" variant="outline" size="sm" onClick={onClick}>{t('dashboard.detail')}</Button>}</div>
}
