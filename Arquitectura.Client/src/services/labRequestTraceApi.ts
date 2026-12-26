import type { LabRequestState } from './labRequestsApi'
import type { OrganizationScope } from '@/components/organizations/organizationScope'
import { runInOrganization } from '@/components/organizations/organizationScope'
import { organizationFailure, organizationRequest, organizationSuccess, parsePositiveBigintText, requestSessionBlob, requestSessionResult, type OrganizationResult } from './organizationsApi'

export type LinkKind='related'|'predecessor'|'replacement'
export interface RequestLink {requestId:string;subject:string;state:LabRequestState;kind:LinkKind;isEarlier:boolean;linkedVersion:string;otherLinkedVersion:string;currentVersion:string;linkedAtUtc:string}
export interface Attachment {id:string;fileName:string;contentType:string;sizeBytes:number;sourceVersion:string;expiresAt:string}
export interface RequestVersion {version:string;state:LabRequestState;lineCount:number;occurredAtUtc:string}
export interface RequestTrace {version:string;canLink:boolean;canAttach:boolean;links:RequestLink[];attachments:Attachment[];versions:RequestVersion[]}

const types=['application/pdf','text/csv','application/vnd.openxmlformats-officedocument.spreadsheetml.sheet']
const record=(v:unknown):Record<string,unknown>|null=>typeof v==='object'&&v!==null&&!Array.isArray(v)?v as Record<string,unknown>:null
const version=(v:unknown):v is string=>typeof v==='string'&&/^[a-f0-9]{16}$/i.test(v)
const guid=(v:unknown):v is string=>typeof v==='string'&&/^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/i.test(v)
const date=(v:unknown):v is string=>typeof v==='string'&&Number.isFinite(Date.parse(v))
const state=(v:unknown):v is LabRequestState=>v==='draft'||v==='submitted'||v==='approved'||v==='rejected'||v==='executed'
const kind=(v:unknown):v is LinkKind=>v==='related'||v==='predecessor'||v==='replacement'
export function parseTrace(value:unknown,requestId:string):RequestTrace|null{
  if(!parsePositiveBigintText(requestId))return null
  const row=record(value)
  if(!row||!version(row.version)||typeof row.canLink!=='boolean'||typeof row.canAttach!=='boolean'||(row.canAttach&&!row.canLink)||!Array.isArray(row.links)||!Array.isArray(row.attachments)||!Array.isArray(row.versions)||row.versions.length>50||row.links.length>50||row.attachments.length>50)return null
  const links:RequestLink[]=[];const attachments:Attachment[]=[];const ids=new Set<string>()
  for(const raw of row.links){
    const l=record(raw);const id=parsePositiveBigintText(l?.requestId)
    if(!l||!id||id===requestId||typeof l.subject!=='string'||!state(l.state)||!kind(l.kind)||typeof l.isEarlier!=='boolean'||l.isEarlier!==(BigInt(requestId)<BigInt(id))||!version(l.linkedVersion)||!version(l.otherLinkedVersion)||!version(l.currentVersion)||!date(l.linkedAtUtc)||ids.has(id+':'+l.kind))return null
    ids.add(id+':'+l.kind);links.push({requestId:id,subject:l.subject,state:l.state,kind:l.kind,isEarlier:l.isEarlier,linkedVersion:l.linkedVersion,otherLinkedVersion:l.otherLinkedVersion,currentVersion:l.currentVersion,linkedAtUtc:l.linkedAtUtc})
  }
  for(const raw of row.attachments){
    const a=record(raw)
    if(!a||!guid(a.id)||typeof a.fileName!=='string'||typeof a.contentType!=='string'||!types.includes(a.contentType)||typeof a.sizeBytes!=='number'||!Number.isSafeInteger(a.sizeBytes)||a.sizeBytes<1||a.sizeBytes>10*1024*1024||!version(a.sourceVersion)||!date(a.expiresAt)||ids.has(a.id))return null
    ids.add(a.id);attachments.push({id:a.id,fileName:a.fileName,contentType:a.contentType,sizeBytes:a.sizeBytes,sourceVersion:a.sourceVersion,expiresAt:a.expiresAt})
  }
  const versions:RequestVersion[]=[]
  for(const raw of row.versions){
    const v=record(raw)
    if(!v||!version(v.version)||!state(v.state)||typeof v.lineCount!=='number'||!Number.isInteger(v.lineCount)||v.lineCount<1||v.lineCount>50||!date(v.occurredAtUtc))return null
    versions.push({version:v.version,state:v.state,lineCount:v.lineCount,occurredAtUtc:v.occurredAtUtc})
  }
  return {version:row.version,canLink:row.canLink,canAttach:row.canAttach,links,attachments,versions}
}
const path=(scope:OrganizationScope,id:string)=>`/${scope.organizationId}/lab-requests/${id}`
async function decode(result:OrganizationResult<unknown>,id:string):Promise<OrganizationResult<RequestTrace>>{
  if(!result.ok)return result
  const parsed=parseTrace(result.value,id)
  return parsed?organizationSuccess(parsed):organizationFailure('invalidResponse')
}
export const labRequestTraceApi={
  read(scope:OrganizationScope,id:string,signal:AbortSignal){
    if(!parsePositiveBigintText(id))return Promise.resolve(organizationFailure('invalidRequest'))
    return runInOrganization(scope,async s=>decode(await organizationRequest(path(scope,id)+'/trace',scope.sessionEpoch,s),id),signal)
  },
  link(scope:OrganizationScope,id:string,otherId:string,relation:LinkKind,current:string,other:string,signal:AbortSignal){
    if(!parsePositiveBigintText(id)||!parsePositiveBigintText(otherId)||id===otherId||!kind(relation)||!version(current)||!version(other))return Promise.resolve(organizationFailure('invalidRequest'))
    return runInOrganization(scope,async s=>decode(await organizationRequest(path(scope,id)+'/links/'+otherId,scope.sessionEpoch,s,{method:'POST',body:{kind:relation,version:current,otherVersion:other}}),id),signal)
  },
  async attach(scope:OrganizationScope,id:string,current:string,file:File,signal:AbortSignal){
    const ext=file.name.toLowerCase().split('.').pop()
    const contentType=ext==='pdf'?types[0]:ext==='csv'?types[1]:ext==='xlsx'?types[2]:null
    if(!parsePositiveBigintText(id)||!version(current)||!contentType||file.size<1||file.size>10*1024*1024)return organizationFailure('invalidRequest')
    return runInOrganization(scope,async s=>{
      const uploaded=await requestSessionResult(`/api/documents/${scope.organizationId}?fileName=${encodeURIComponent(file.name)}`,scope.sessionEpoch,s,{method:'POST',headers:{'Content-Type':contentType},body:file})
      if(!uploaded.ok)return uploaded
      const doc=record(uploaded.value)
      if(!doc||!guid(doc.id))return organizationFailure('invalidResponse')
      return decode(await organizationRequest(path(scope,id)+'/attachments/'+doc.id,scope.sessionEpoch,s,{method:'POST',body:{version:current}}),id)
    },signal)
  },
  download(scope:OrganizationScope,doc:Attachment,signal:AbortSignal){
    return runInOrganization(scope,s=>requestSessionBlob(`/api/documents/${scope.organizationId}/${doc.id}/content`,scope.sessionEpoch,s,doc.contentType),signal)
  }
}
