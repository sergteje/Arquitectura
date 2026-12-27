import { runInOrganization,type OrganizationScope } from '@/components/organizations/organizationScope'
import { organizationFailure,organizationSuccess,parsePositiveBigintText,requestSessionResult,type OrganizationResult } from './organizationsApi'
import { isVersion,isDocumentNumber,type LabRequest,type LabRequestState } from './labRequestsApi'

export type LabWorkflowAction='submit'|'approve'|'reject'|'execute'
interface TransitionRule {source:LabRequestState;target:LabRequestState;permission:string;flag:'canSubmit'|'canApprove'|'canReject'|'canExecute'}
const rules:Readonly<Record<LabWorkflowAction,TransitionRule>>={
  submit:{source:'draft',target:'submitted',permission:'requests.write',flag:'canSubmit'},
  approve:{source:'submitted',target:'approved',permission:'requests.approve',flag:'canApprove'},
  reject:{source:'submitted',target:'rejected',permission:'requests.approve',flag:'canReject'},
  execute:{source:'approved',target:'executed',permission:'requests.execute',flag:'canExecute'},
}
const actions:LabWorkflowAction[]=['submit','approve','reject','execute']
/** The flags are server-derived UI hints, never authorization. Unknown/missing flags fail closed. */
export function availableWorkflowActions(record:LabRequest,grants:readonly string[]):LabWorkflowAction[]{
  if(!grants.includes('requests.read'))return []
  return actions.filter(action=>{
    const rule=rules[action]
    return record.state===rule.source&&record[rule.flag]===true&&grants.includes(rule.permission)
  })
}
export function workflowTarget(action:LabWorkflowAction):LabRequestState {return rules[action].target}
function validAction(value:unknown):value is LabWorkflowAction {return typeof value==='string'&&actions.includes(value as LabWorkflowAction)}
function validKey(value:unknown):value is string {return typeof value==='string'&&/^[A-Za-z0-9._:-]{1,128}$/.test(value)}

/** Never stored in URL/cache/storage. The immutable intent belongs to one exact live scope object. */
export interface WorkflowIntent {
  readonly lease:OrganizationScope;readonly requestId:string;readonly action:LabWorkflowAction;readonly version:string;readonly key:string
}
export interface WorkflowReceipt {organizationId:string;requestId:string;state:LabRequestState;version:string;occurredAtUtc:string;documentNumber?:string}
export function createWorkflowIntent(scope:OrganizationScope,record:LabRequest,action:LabWorkflowAction,
  keyFactory:()=>string=()=>crypto.randomUUID()):OrganizationResult<WorkflowIntent>{
  if(!scope.isCurrent()||record.organizationId!==scope.organizationId||!parsePositiveBigintText(record.requestId)||!isVersion(record.version)||!availableWorkflowActions(record,scope.permissions).includes(action))return organizationFailure('invalidRequest')
  const key=keyFactory()
  if(!validKey(key))return organizationFailure('invalidRequest')
  return organizationSuccess(Object.freeze({lease:scope,requestId:record.requestId,action,version:record.version,key}))
}
function record(value:unknown):Record<string,unknown>|null{return typeof value==='object'&&value!==null&&!Array.isArray(value)?value as Record<string,unknown>:null}
export function parseWorkflowReceipt(value:unknown,intent:WorkflowIntent):WorkflowReceipt|null {
  const row=record(value);const target=rules[intent.action]?.target;const occurred=intent.action==='submit'?row?.submittedAtUtc:row?.transitionedAtUtc
  if(!row||!target||row.organizationId!==intent.lease.organizationId||row.requestId!==intent.requestId||row.state!==target||!isVersion(row.version)||row.version.toUpperCase()===intent.version.toUpperCase()||typeof occurred!=='string'||!Number.isFinite(Date.parse(occurred)))return null
  if(row.documentNumber!=null&&!isDocumentNumber(row.documentNumber))return null
  return {organizationId:intent.lease.organizationId,requestId:intent.requestId,state:target,version:row.version,occurredAtUtc:occurred,...(isDocumentNumber(row.documentNumber)?{documentNumber:row.documentNumber}:{})}
}

/** Replaying an uncertain intent uses its original request/version/key. Never create a key here. */
export function executeWorkflowIntent(scope:OrganizationScope,intent:WorkflowIntent,signal:AbortSignal):Promise<OrganizationResult<WorkflowReceipt>>{
  if(!scope.isCurrent()||intent.lease!==scope||!parsePositiveBigintText(intent.requestId)||!isVersion(intent.version)||!validKey(intent.key)||!validAction(intent.action)||!scope.permissions.includes('requests.read')||!scope.permissions.includes(rules[intent.action].permission))return Promise.resolve(organizationFailure('invalidRequest'))
  const suffix=intent.action==='submit'?'/submit':`/transitions/${intent.action}`
  return runInOrganization(scope,async s=>{
    const result=await requestSessionResult(`/api/organizations/${scope.organizationId}/lab-requests/${intent.requestId}${suffix}`,scope.sessionEpoch,s,{method:'POST',headers:{'Content-Type':'application/json','Idempotency-Key':intent.key},body:JSON.stringify({version:intent.version})})
    if(!result.ok)return result
    const receipt=parseWorkflowReceipt(result.value,intent)
    return receipt===null?organizationFailure('invalidResponse'):organizationSuccess(receipt)
  },signal,intent.action==='approve'||intent.action==='reject'?{expectedForbiddenCode:'LAB_REQUEST_SEPARATION_REQUIRED'}:undefined)
}

export type WorkflowHistoryAction='created'|'updated'|'submitted'|'approved'|'rejected'|'executed'
export interface WorkflowHistoryItem {action:WorkflowHistoryAction;previousState:LabRequestState|null;state:LabRequestState;occurredAtUtc:string}
export interface WorkflowHistoryPage {items:WorkflowHistoryItem[];totalCount:number;page:number;pageSize:number}
export const WORKFLOW_HISTORY_PAGE_SIZE=20
export const WORKFLOW_HISTORY_MAX_PAGE=1_000_000
const historyRules:Readonly<Record<WorkflowHistoryAction,readonly [LabRequestState|null,LabRequestState]>>={
  created:[null,'draft'],updated:['draft','draft'],submitted:['draft','submitted'],approved:['submitted','approved'],rejected:['submitted','rejected'],executed:['approved','executed'],
}
export function parseWorkflowHistory(value:unknown,page:number,pageSize:number):WorkflowHistoryPage|null{
  const row=record(value)
  if(!row||row.page!==page||row.pageSize!==pageSize||typeof row.totalCount!=='number'||!Number.isSafeInteger(row.totalCount)||row.totalCount<0||!Array.isArray(row.items)||row.items.length>pageSize||row.items.length>row.totalCount)return null
  const items:WorkflowHistoryItem[]=[]
  for(const raw of row.items){
    const item=record(raw);const action=item?.action
    if(!item||typeof action!=='string'||!Object.prototype.hasOwnProperty.call(historyRules,action))return null
    const [previous,state]=historyRules[action as WorkflowHistoryAction]
    if(item.previousState!==previous||item.state!==state||typeof item.occurredAtUtc!=='string'||!Number.isFinite(Date.parse(item.occurredAtUtc)))return null
    items.push({action:action as WorkflowHistoryAction,previousState:previous,state,occurredAtUtc:item.occurredAtUtc})
  }
  return {items,totalCount:row.totalCount,page,pageSize}
}
export function getWorkflowHistory(scope:OrganizationScope,requestId:string,page:number,pageSize:number,signal:AbortSignal):Promise<OrganizationResult<WorkflowHistoryPage>>{
  if(!scope.isCurrent()||!parsePositiveBigintText(requestId)||!Number.isSafeInteger(page)||page<1||page>WORKFLOW_HISTORY_MAX_PAGE||!Number.isInteger(pageSize)||pageSize<1||pageSize>50||!scope.permissions.some(grant=>grant==='requests.read'||grant==='requests.read.own'))return Promise.resolve(organizationFailure('invalidRequest'))
  return runInOrganization(scope,async s=>{
    const result=await requestSessionResult(`/api/organizations/${scope.organizationId}/lab-requests/${requestId}/history?page=${page}&pageSize=${pageSize}`,scope.sessionEpoch,s)
    if(!result.ok)return result
    const history=parseWorkflowHistory(result.value,page,pageSize)
    return history===null?organizationFailure('invalidResponse'):organizationSuccess(history)
  },signal)
}
