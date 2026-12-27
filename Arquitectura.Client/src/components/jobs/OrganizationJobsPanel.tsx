import { useMemo,useRef,useState } from 'react'
import { useQuery,useQueryClient } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/common'
import { DataGrid } from '@/components/data-grid'
import type { GridColumnDefinition,GridDefinition,GridRow } from '@/components/data-grid/types'
import { organizationQueryKey,useOrganizationScope,useScopedOperation } from '@/components/organizations/organizationScope'
import { t,translate,useUiLocale,type UiLocale,type UiTextKey } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { useTheme } from '@/lib/theme'
import { canReadJobs,isActiveJob,JOBS_PAGE_SIZE,organizationJobsApi,type JobState,type ScopedJob } from '@/services/organizationJobsApi'
import type { OrganizationFailure } from '@/services/organizationsApi'
import { jobPolling,scopedJobsFilters } from './jobsQueries'
import { downloadBlob } from '@/shared/utils/downloadBlob'
import { InlineFeedback } from '@/shared/ui/operationalFeedback'

type Notice={key:UiTextKey;problem?:OrganizationFailure['error'];error:boolean}
type JobRow=GridRow&{Id:string;job:ScopedJob}
const jobStateVariants:Record<JobState,string>={pending:'warning',running:'info',completed:'success',failed:'destructive',cancelled:'secondary'}
function column(key:string,title:string,order:number,renderer='text'):GridColumnDefinition{
  return {key,title,description:null,dataType:renderer==='datetime'?'datetime':'string',renderer,format:null,defaultVisible:true,order,width:renderer==='datetime'?170:150,minWidth:100,maxWidth:260,alignment:'left',sortable:false,filterable:false,searchable:false,resizable:false,reorderable:false,pinnable:false,alwaysVisible:true,filterType:null,allowedOperators:[],defaultValue:null,metadata:null}
}
function definition(locale:UiLocale):GridDefinition{
  const label=(key:UiTextKey)=>translate(locale,key)
  const stateColumn:GridColumnDefinition={...column('State',label('jobs.state'),4,'status'),dataType:'status',metadata:{
    options:(Object.keys(jobStateVariants) as JobState[]).map(value=>({value,label:label(`jobs.state.${value}`)})),variants:jobStateVariants,
  }}
  return {tableKey:'OrganizationJobs',title:label('jobs.title'),description:null,definitionVersion:1,defaultPageSize:JOBS_PAGE_SIZE,maxPageSize:JOBS_PAGE_SIZE,defaultDensity:'comfortable',capabilities:{globalSearch:false,columnReorder:false,columnResize:false,columnVisibility:false,columnPinning:false,selection:false,export:false},columns:[column('Reference',label('jobs.reference'),1),column('Type',label('jobs.type'),2),column('Format',label('jobs.format'),3),stateColumn,column('CreatedAt',label('jobs.createdAt'),5,'datetime'),column('ExpiresAt',label('jobs.expiresAt'),6,'datetime')]}
}
/** The local visual grid only displays a single already authorized server page; no local persistence. */
export function OrganizationJobsPanel(){
  const scope=useOrganizationScope()
  if(!canReadJobs(scope.permissions))return null
  return <JobsPanel/>
}
function JobsPanel(){
  const locale=useUiLocale();const scope=useOrganizationScope();const client=useQueryClient();const {resolvedTheme}=useTheme()
  const [page,setPage]=useState(1);const [confirmId,setConfirmId]=useState<string|null>(null);const [notice,setNotice]=useState<Notice|null>(null)
  const {start,current,finish,pending:busy}=useScopedOperation(scope)
  const pollWindow=useRef({key:'',until:0})
  const query=useQuery({queryKey:organizationQueryKey(scope,['jobs',page,JOBS_PAGE_SIZE],locale),queryFn:({signal})=>organizationJobsApi.list(scope,page,JOBS_PAGE_SIZE,signal),retry:false,staleTime:0,refetchOnWindowFocus:'always',refetchOnReconnect:'always',refetchInterval:query=>{
    if(query.state.status==='error')return false
    const next=jobPolling(query.state.data?.ok?query.state.data.value.items:[],pollWindow.current,Date.now())
    pollWindow.current=next.window
    return next.interval
  },refetchIntervalInBackground:false})
  const list=!query.isError&&query.data?.ok?query.data.value:null
  const failure=query.data?.ok===false?query.data.error:undefined
  const gridDefinition=useMemo(()=>definition(locale),[locale]) // locale changes display labels only.
  const rows:JobRow[]=(list?.items??[]).map(job=>({Id:`${job.kind}:${job.id}`,Reference:job.id.slice(0,8),Type:t(`jobs.kind.${job.kind}`),Format:job.format.toUpperCase(),State:job.state,CreatedAt:job.createdAt,ExpiresAt:job.expiresAt,job}))
  const confirmed=list?.items.find(job=>job.kind==='pdf-report'&&job.id===confirmId&&job.canCancel&&isActiveJob(job.state))
  async function actOn(job:ScopedJob,action:'cancel'|'download'){
    const signal=start();if(!signal)return
    setNotice(null)
    try{
      if(action==='cancel'){
        const result=await organizationJobsApi.cancel(scope,job,signal)
        if(!current(signal))return
        if(result.ok)setNotice({key:'jobs.cancelled',error:false})
        else if(result.error.kind==='invalidResponse'||(result.error.status??0)>=500)setNotice({key:'jobs.cancelUnconfirmed',error:true})
        else setNotice({key:'jobs.actionFailed',problem:result.error,error:true})
      }else{
        const result=await organizationJobsApi.download(scope,job,signal)
        if(!current(signal))return
        if(result.ok)downloadBlob(result.value.blob,result.value.fileName)
        else setNotice({key:'jobs.downloadFailed',problem:result.error,error:true})
      }
    }catch{if(current(signal))setNotice({key:action==='cancel'?'jobs.cancelUnconfirmed':'jobs.downloadFailed',error:true})}
    finally{if(finish(signal)){setConfirmId(null);void client.invalidateQueries(scopedJobsFilters(scope))}}
  }
  function confirm(){
    // The job may finish while the user is deciding. Never dispatch a stale action.
    if(!confirmed){setConfirmId(null);setNotice({key:'jobs.noLongerCancellable',error:true});return}
    void actOn(confirmed,'cancel')
  }
  return <section aria-label={t('jobs.title')} className="min-w-0 space-y-4 rounded-lg border border-border bg-card p-4">
    <div className="flex min-w-0 flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
      <div className="min-w-0 space-y-1">
        <h3 className="text-base font-semibold">{t('jobs.title')}</h3>
        <p className="text-sm text-muted-foreground">{t('jobs.description')}</p>
      </div>
      <Button type="button" variant="outline" className="min-h-11 shrink-0 self-start sm:min-h-9"
        disabled={query.isFetching||busy} onClick={()=>{pollWindow.current={key:'',until:0};void query.refetch()}}>{t('jobs.refresh')}</Button>
    </div>
    {query.isPending && <InlineFeedback tone="info" role="status">{t('jobs.loading')}</InlineFeedback>}
    {(query.isError||failure) && <InlineFeedback tone="destructive" role="alert">{problemMessage(failure,t('jobs.loadFailed'))}</InlineFeedback>}
    {list && <>
      <DataGrid definition={gridDefinition} data={rows} rowIdKey="Id" persistence={false} showToolbar={false} showFilters={false} showPagination={false} showViews={false} showExport={false}
        emptyTitle={t('jobs.empty')} emptyDescription={t('jobs.emptyDescription')}
        rowActions={(row:JobRow)=><div className="flex flex-wrap items-center justify-end gap-2">
          {row.job.canDownload && <Button type="button" variant="outline" size="sm" disabled={busy} onClick={()=>void actOn(row.job,'download')}>{t('jobs.download')}</Button>}
          {row.job.canCancel && <Button type="button" variant="outline" size="sm" disabled={busy} onClick={()=>setConfirmId(row.job.id)}>{t('jobs.cancel')}</Button>}
          {row.job.state==='completed'&&!row.job.canDownload && <span className="text-xs text-muted-foreground">{t('jobs.resultUnavailable')}</span>}
          {row.job.state==='failed' && <span className="text-xs text-destructive">{problemMessage({code:row.job.errorCode??undefined},t('jobs.failedHint'))}</span>}
        </div>}/>
      <div className="flex min-w-0 flex-wrap items-center justify-between gap-3 border-t border-border pt-3 text-sm">
        <span role="status" className="min-w-0 tabular-nums text-muted-foreground">{t('jobs.page',{page,total:new Intl.NumberFormat(locale).format(list.totalCount)})}</span>
        <div className="flex flex-wrap gap-2">
          <Button type="button" variant="outline" size="sm" disabled={page===1||query.isFetching||busy} onClick={()=>setPage(value=>Math.max(1,value-1))}>{t('jobs.previous')}</Button>
          <Button type="button" variant="outline" size="sm" disabled={page*JOBS_PAGE_SIZE>=list.totalCount||query.isFetching||busy} onClick={()=>setPage(value=>value+1)}>{t('jobs.next')}</Button>
        </div>
      </div>
    </>}
    {notice && <InlineFeedback role={notice.error?'alert':'status'} tone={!notice.error?'success':notice.key==='jobs.cancelUnconfirmed'||notice.key==='jobs.noLongerCancellable'?'warning':'destructive'}>{problemMessage(notice.problem,t(notice.key))}</InlineFeedback>}
    <ConfirmDialog isOpen={confirmId!==null} isDark={resolvedTheme==='dark'} isPending={busy} title={t('jobs.cancelTitle')} description={t('jobs.cancelDescription')} confirmLabel={t('jobs.confirmCancel')} cancelLabel={t('common.close')} closeOnConfirm={false} onOpenChange={open=>{if(!open&&!busy)setConfirmId(null)}} onConfirm={confirm}/>
  </section>
}
