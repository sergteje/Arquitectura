import { runInOrganization,type OrganizationScope } from '@/components/organizations/organizationScope'
import { organizationFailure,organizationRequest,organizationSuccess,parsePositiveBigintText,type OrganizationResult } from './organizationsApi'

export type NotificationKind='lab-request.created'|'lab-request.updated'|'lab-request.submitted'|'lab-request.approved'|'lab-request.rejected'|'lab-request.executed'
export interface InboxNotification { notificationId:string;requestId:string;kindCode:NotificationKind;occurredAtUtc:string;isRead:boolean }
export interface InboxPage { items:InboxNotification[];nextBeforeId:string|null;unreadCount:string }
export const INBOX_PAGE_SIZE=30
const kinds=new Set<NotificationKind>(['lab-request.created','lab-request.updated','lab-request.submitted','lab-request.approved','lab-request.rejected','lab-request.executed'])
function row(value:unknown):Record<string,unknown>|null {return typeof value==='object'&&value!==null&&!Array.isArray(value)?value as Record<string,unknown>:null}
export function canReadInbox(grants:readonly string[]){return grants.includes('notifications.read.own')&&(grants.includes('requests.read')||grants.includes('requests.read.own'))}
export function parseUnreadCount(value:unknown):string|null {return value==='0'?'0':parsePositiveBigintText(value)}
function before(a:string,b:string){return a.length!==b.length?a.length<b.length:a<b}

/** Never coerce BIGINT IDs/counts through Number or retain arbitrary backend fields. */
export function parseInboxPage(value:unknown,beforeId:string|null,limit:number):InboxPage|null {
  const page=row(value);const unread=parseUnreadCount(page?.unreadCount)
  const next=page?.nextBeforeId===null?null:parsePositiveBigintText(page?.nextBeforeId)
  if(!page||!unread||!Array.isArray(page.items)||page.items.length>limit||(page.nextBeforeId!==null&&!next))return null
  const items:InboxNotification[]=[];let previous=beforeId
  for(const raw of page.items){
    const item=row(raw);const id=parsePositiveBigintText(item?.notificationId);const requestId=parsePositiveBigintText(item?.requestId)
    if(!item||!id||!requestId||(previous!==null&&!before(id,previous))||typeof item.kindCode!=='string'||!kinds.has(item.kindCode as NotificationKind)||typeof item.occurredAtUtc!=='string'||!Number.isFinite(Date.parse(item.occurredAtUtc))||typeof item.isRead!=='boolean')return null
    previous=id;items.push({notificationId:id,requestId,kindCode:item.kindCode as NotificationKind,occurredAtUtc:item.occurredAtUtc,isRead:item.isRead})
  }
  if(next!==null&&(items.length!==limit||next!==items[items.length-1]?.notificationId))return null
  if(BigInt(unread)<BigInt(items.filter(item=>!item.isRead).length))return null
  return {items,nextBeforeId:next,unreadCount:unread}
}
function path(scope:OrganizationScope){return `/${scope.organizationId}/notifications`}
export const organizationNotificationsApi={
  list(scope:OrganizationScope,beforeId:string|null,limit:number,signal:AbortSignal):Promise<OrganizationResult<InboxPage>>{
    if(!canReadInbox(scope.permissions)||(beforeId!==null&&!parsePositiveBigintText(beforeId))||!Number.isInteger(limit)||limit<1||limit>100)return Promise.resolve(organizationFailure('invalidRequest'))
    const params=new URLSearchParams({limit:String(limit)});if(beforeId!==null)params.set('beforeId',beforeId)
    return runInOrganization(scope,async s=>{
      const result=await organizationRequest(`${path(scope)}?${params}`,scope.sessionEpoch,s)
      if(!result.ok)return result
      const parsed=parseInboxPage(result.value,beforeId,limit)
      return parsed===null?organizationFailure('invalidResponse'):organizationSuccess(parsed)
    },signal)
  },
  markRead(scope:OrganizationScope,id:string,signal:AbortSignal):Promise<OrganizationResult<null>>{
    if(!canReadInbox(scope.permissions)||!parsePositiveBigintText(id))return Promise.resolve(organizationFailure('invalidRequest'))
    return runInOrganization(scope,async s=>{
      const result=await organizationRequest(`${path(scope)}/${id}/read`,scope.sessionEpoch,s,{method:'PUT'})
      return result.ok?(result.value===null?organizationSuccess(null):organizationFailure('invalidResponse')):result
    },signal)
  },
}
