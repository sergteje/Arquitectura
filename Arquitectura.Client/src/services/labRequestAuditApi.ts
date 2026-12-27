import { runInOrganization,type OrganizationScope } from '@/components/organizations/organizationScope'
import { organizationFailure,organizationSuccess,parsePositiveBigintText,requestSessionResult,type OrganizationResult } from './organizationsApi'
import type { LabRequestState } from './labRequestsApi'
import type { WorkflowHistoryAction } from './labRequestWorkflowApi'

export const auditActions:readonly WorkflowHistoryAction[]=['created','updated','submitted','approved','rejected','executed']
const states:readonly LabRequestState[]=['draft','submitted','approved','rejected','executed']
export const auditPageSize=20
export const auditMaxPage=1_000_000
export interface AuditFilter {requestId:string;actorId:string;action:WorkflowHistoryAction|''}
interface AuditItem {auditId:string;requestId:string;actorUserId:number;action:WorkflowHistoryAction;previousState:LabRequestState|null;state:LabRequestState;previousLineCount:number|null;lineCount:number;occurredAtUtc:string}
export interface AuditPage {items:AuditItem[];page:number;pageSize:number;totalCount:number}
export function canReadRequestAudit(grants:readonly string[]) {
  return grants.includes('requests.audit.read')&&grants.some(code=>code==='requests.read'||code==='requests.read.own')
}
export function validAuditFilter(filter:AuditFilter) {
  return (!filter.requestId||!!parsePositiveBigintText(filter.requestId))&&(!filter.actorId||(/^[1-9][0-9]{0,9}$/.test(filter.actorId)&&Number(filter.actorId)<=2147483647))&&(!filter.action||auditActions.includes(filter.action))
}
function record(value:unknown):Record<string,unknown>|null{return typeof value==='object'&&value!==null&&!Array.isArray(value)?value as Record<string,unknown>:null}
function boundedNumber(value:unknown,min:number,max:number):value is number{return typeof value==='number'&&Number.isSafeInteger(value)&&value>=min&&value<=max}
function state(value:unknown):value is LabRequestState{return typeof value==='string'&&states.includes(value as LabRequestState)}
function action(value:unknown):value is WorkflowHistoryAction{return typeof value==='string'&&auditActions.includes(value as WorkflowHistoryAction)}
export function parseAuditPage(raw:unknown,page:number,filter:AuditFilter):AuditPage|null {
  const dto=record(raw)
  if(!dto||dto.page!==page||dto.pageSize!==auditPageSize||!boundedNumber(dto.totalCount,0,Number.MAX_SAFE_INTEGER)||!Array.isArray(dto.items)||dto.items.length>auditPageSize||dto.items.length>dto.totalCount)return null
  const items:AuditItem[]=[]
  for(const entry of dto.items){
    const row=record(entry)
    if(!row||typeof row.auditId!=='string'||!parsePositiveBigintText(row.auditId)||typeof row.requestId!=='string'||!parsePositiveBigintText(row.requestId)||!boundedNumber(row.actorUserId,1,2147483647)||!action(row.action)||!state(row.state)||(row.previousState!==null&&!state(row.previousState))||!boundedNumber(row.lineCount,1,50)||(row.previousLineCount!==null&&!boundedNumber(row.previousLineCount,0,50))||typeof row.occurredAtUtc!=='string'||!Number.isFinite(Date.parse(row.occurredAtUtc))||(filter.requestId&&row.requestId!==filter.requestId)||(filter.actorId&&row.actorUserId!==Number(filter.actorId))||(filter.action&&row.action!==filter.action))return null
    items.push({auditId:row.auditId,requestId:row.requestId,actorUserId:row.actorUserId,action:row.action,state:row.state,previousState:row.previousState,lineCount:row.lineCount,previousLineCount:row.previousLineCount,occurredAtUtc:row.occurredAtUtc})
  }
  return {items,page,pageSize:auditPageSize,totalCount:dto.totalCount}
}
export async function listRequestAudit(scope:OrganizationScope,filter:AuditFilter,page:number,signal:AbortSignal):Promise<OrganizationResult<AuditPage>> {
  if(!scope.isCurrent()||!canReadRequestAudit(scope.permissions)||!validAuditFilter(filter)||!boundedNumber(page,1,auditMaxPage))return organizationFailure('invalidRequest')
  const query=new URLSearchParams({page:String(page),pageSize:String(auditPageSize)})
  if(filter.requestId)query.set('requestId',filter.requestId)
  if(filter.actorId)query.set('actorUserId',filter.actorId)
  if(filter.action)query.set('action',filter.action)
  return runInOrganization(scope,async s=>{
    const result=await requestSessionResult(`/api/organizations/${scope.organizationId}/lab-requests/audit?${query}`,scope.sessionEpoch,s)
    if(!result.ok)return result
    const parsed=parseAuditPage(result.value,page,filter)
    return parsed?organizationSuccess(parsed):organizationFailure('invalidResponse')
  },signal)
}
