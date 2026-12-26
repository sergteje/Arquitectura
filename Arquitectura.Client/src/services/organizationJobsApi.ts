import { runInOrganization, type OrganizationScope } from '@/components/organizations/organizationScope'
import type { UiLocale } from '@/lib/uiText'
import { organizationFailure, organizationRequest, organizationSuccess, parsePositiveBigintText, requestSessionBlob, requestSessionResult, type OrganizationResult } from './organizationsApi'

export type JobKind = 'pdf-report' | 'grid-export'
export type JobState = 'pending' | 'running' | 'completed' | 'failed' | 'cancelled'
export type JobFormat = 'pdf' | 'csv' | 'xlsx'
export interface ScopedJob {
  id: string; kind: JobKind; state: JobState; format: JobFormat
  createdAt: string; expiresAt: string | null
  canDownload: boolean; canCancel: boolean; canRetry: false; errorCode: string | null
}
export interface ScopedJobsPage { items: ScopedJob[]; page: number; pageSize: number; totalCount: number }
export const JOBS_PAGE_SIZE = 20
const states = new Set<JobState>(['pending','running','completed','failed','cancelled'])
const formats = new Set<JobFormat>(['csv','xlsx','pdf'])
const contentTypes: Record<JobFormat,string> = { pdf:'application/pdf',csv:'text/csv',xlsx:'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' }
function record(value: unknown): Record<string,unknown> | null { return typeof value==='object'&&value!==null&&!Array.isArray(value)?value as Record<string,unknown>:null }
export function parseJobId(value: unknown): string | null { return typeof value==='string'&&/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)&&value!=='00000000-0000-0000-0000-000000000000'?value.toLowerCase():null }
function date(value:unknown):value is string { return typeof value==='string'&&Number.isFinite(Date.parse(value)) }
function integer(value:unknown,min:number,max:number):value is number { return typeof value==='number'&&Number.isSafeInteger(value)&&value>=min&&value<=max }
function code(value:unknown):value is string|null { return value===null||(typeof value==='string'&&/^[A-Z][A-Z0-9_]{0,63}$/.test(value)) }
export function canReadJobs(grants:readonly string[]) { return grants.includes('jobs.read') }
export function canGeneratePdf(grants:readonly string[]) { return ['jobs.read','requests.read','documents.read','documents.write'].every(grant=>grants.includes(grant)) }
function canCancelPdf(grants:readonly string[]) { return canGeneratePdf(grants)&&grants.includes('jobs.manage') }
function canReadPdf(grants:readonly string[]) { return ['jobs.read','requests.read','documents.read'].every(grant=>grants.includes(grant)) }
function canReadGrid(grants:readonly string[]) { return canReadJobs(grants)&&(grants.includes('requests.read')||grants.includes('requests.read.own')) }
export function isActiveJob(state:JobState) { return state==='pending'||state==='running' }

export function parseJobsPage(value:unknown,scope:OrganizationScope,page:number,pageSize:number):ScopedJobsPage|null {
  const row=record(value)
  if(!row||row.page!==page||row.pageSize!==pageSize||!integer(row.totalCount,0,Number.MAX_SAFE_INTEGER)||!Array.isArray(row.items)||row.items.length>pageSize||row.items.length>row.totalCount)return null
  const items:ScopedJob[]=[];const ids=new Set<string>()
  for(const raw of row.items){
    const item=record(raw);const id=parseJobId(item?.id)
    if(!item||!id||(item.kind!=='pdf-report'&&item.kind!=='grid-export')||typeof item.state!=='string'||!states.has(item.state as JobState)
      ||typeof item.format!=='string'||!formats.has(item.format as JobFormat)||!date(item.createdAt)||!(item.expiresAt===null||date(item.expiresAt))
      ||typeof item.canDownload!=='boolean'||typeof item.canCancel!=='boolean'||item.canRetry!==false||!code(item.errorCode))return null
    const kind=item.kind;const state=item.state as JobState;const format=item.format as JobFormat
    if((kind==='pdf-report'?(format!=='pdf'||!canReadPdf(scope.permissions)):(format==='pdf'||!canReadGrid(scope.permissions)||state==='cancelled'))
      ||(item.canDownload&&state!=='completed')||(item.canCancel&&(kind!=='pdf-report'||!isActiveJob(state)||!canCancelPdf(scope.permissions)))
      ||(item.errorCode!==null&&state!=='failed')||ids.has(`${kind}:${id}`))return null
    ids.add(`${kind}:${id}`);items.push({id,kind,state,format,createdAt:item.createdAt,expiresAt:item.expiresAt,canDownload:item.canDownload,canCancel:item.canCancel,canRetry:false,errorCode:item.errorCode})
  }
  return {items,page,pageSize,totalCount:row.totalCount}
}
function decode<T>(result:OrganizationResult<unknown>,parser:(value:unknown)=>T|null):OrganizationResult<T>{ if(!result.ok)return result;const value=parser(result.value);return value===null?organizationFailure('invalidResponse'):organizationSuccess(value) }
interface PdfStatus { id:string;requestId:string;state:'Pending'|'Running'|'Completed'|'Failed'|'Cancelled';documentId:string|null }
function parsePdfStatus(value:unknown,expectedId?:string,expectedRequest?:string,expectedLocale?:UiLocale):PdfStatus|null{
  const row=record(value);const id=parseJobId(row?.id);const requestId=parsePositiveBigintText(row?.requestId);const documentId=row?.documentId===null?null:parseJobId(row?.documentId)
  if(!row||!id||!requestId||(expectedId!==undefined&&id!==expectedId)||(expectedRequest!==undefined&&requestId!==expectedRequest)
    ||!['Pending','Running','Completed','Failed','Cancelled'].includes(String(row.state))||typeof row.sourceVersion!=='string'||!/^[a-f0-9]{16}$/i.test(row.sourceVersion)
    ||(row.locale!=='es-ES'&&row.locale!=='en-US')||(expectedLocale!==undefined&&row.locale!==expectedLocale)||!date(row.createdAt)||!date(row.expiresAt)||(row.documentId!==null&&!documentId)||(!code(row.errorCode))||(row.state!=='Completed'&&documentId!==null))return null
  return {id,requestId,state:row.state as PdfStatus['state'],documentId}
}
function jobPath(scope:OrganizationScope){return `/${scope.organizationId}/jobs`}
function pdfPath(scope:OrganizationScope,id:string){return `/api/documents/${scope.organizationId}/reports/${id}`}
function gridPath(scope:OrganizationScope,id:string){return `/${scope.organizationId}/datatable/exports/${id}`}
export const organizationJobsApi={
  list(scope:OrganizationScope,page:number,pageSize:number,signal:AbortSignal){
    if(!canReadJobs(scope.permissions)||!integer(page,1,1_000_000)||!integer(pageSize,1,100))return Promise.resolve(organizationFailure('invalidRequest'))
    return runInOrganization(scope,async s=>decode(await organizationRequest(`${jobPath(scope)}?page=${page}&pageSize=${pageSize}`,scope.sessionEpoch,s),value=>parseJobsPage(value,scope,page,pageSize)),signal)
  },
  generatePdf(scope:OrganizationScope,requestId:string,locale:UiLocale,signal:AbortSignal){
    if(!parsePositiveBigintText(requestId)||!canGeneratePdf(scope.permissions))return Promise.resolve(organizationFailure('invalidRequest'))
    return runInOrganization(scope,async s=>decode(await requestSessionResult(pdfPath(scope,requestId),scope.sessionEpoch,s,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({locale})}),value=>parsePdfStatus(value,undefined,requestId,locale)),signal)
  },
  cancel(scope:OrganizationScope,job:ScopedJob,signal:AbortSignal){
    const id=parseJobId(job.id)
    if(!id||job.kind!=='pdf-report'||!job.canCancel||!isActiveJob(job.state)||!canCancelPdf(scope.permissions))return Promise.resolve(organizationFailure('invalidRequest'))
    return runInOrganization(scope,async s=>{const result=await organizationRequest(`${jobPath(scope)}/pdf-report/${id}`,scope.sessionEpoch,s,{method:'DELETE'});return result.ok?(result.value===null?organizationSuccess(null):organizationFailure('invalidResponse')):result},signal)
  },
  download(scope:OrganizationScope,job:ScopedJob,signal:AbortSignal):Promise<OrganizationResult<{blob:Blob;fileName:string}>>{
    const id=parseJobId(job.id)
    if(!id||job.state!=='completed'||!job.canDownload||(job.kind==='pdf-report'?!canReadPdf(scope.permissions)||job.format!=='pdf':!canReadGrid(scope.permissions)||job.format==='pdf'))return Promise.resolve(organizationFailure('invalidRequest'))
    return runInOrganization(scope,async s=>{
      let path:string
      if(job.kind==='pdf-report'){
        const status=decode(await requestSessionResult(pdfPath(scope,id),scope.sessionEpoch,s),value=>parsePdfStatus(value,id))
        if(!status.ok)return status
        if(status.value.state!=='Completed'||!status.value.documentId)return organizationFailure('http',404,'PDF_JOB_NOT_AVAILABLE')
        path=`/api/documents/${scope.organizationId}/${status.value.documentId}/content`
      }else{
        const status=await organizationRequest(gridPath(scope,id),scope.sessionEpoch,s)
        if(!status.ok)return status
        const row=record(status.value);const fixedPath=`/api/organizations${gridPath(scope,id)}/download`
        if(!row||parseJobId(row.requestId)!==id)return organizationFailure('invalidResponse')
        if(row.status!=='Completed'||row.downloadUrl!==fixedPath)return organizationFailure('http',409,'EXPORT_NOT_READY')
        // Never follow a server-supplied link; verify it describes the expected fixed endpoint.
        path=fixedPath
      }
      const result=await requestSessionBlob(path,scope.sessionEpoch,s,contentTypes[job.format])
      return result.ok?organizationSuccess({blob:result.value,fileName:`${job.kind}-${id}.${job.format}`}):result
    },signal)
  },
}
