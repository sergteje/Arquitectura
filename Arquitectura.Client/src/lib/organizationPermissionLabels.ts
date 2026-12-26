import { t,type UiTextKey } from './uiText'

/** Presentation catalogue only. Actual choices come from effective server grants. */
const labels:Readonly<Record<string,UiTextKey>>={
  'organizations.roles.manage':'permissions.rolesManage',
  'organizations.members.manage':'permissions.membersManage',
  'requests.read':'permissions.requestsRead',
  'requests.read.own':'permissions.requestsReadOwn',
  'requests.audit.read':'permissions.requestsAuditRead',
  'requests.notes.read':'permissions.requestsNotesRead',
  'requests.customFields.manage':'permissions.requestsCustomFieldsManage',
  'requests.write':'permissions.requestsWrite',
  'requests.approve':'permissions.requestsApprove',
  'requests.execute':'permissions.requestsExecute',
  'documents.read':'permissions.documentsRead',
  'documents.write':'permissions.documentsWrite',
  'documents.delete':'permissions.documentsDelete',
  'jobs.read':'permissions.jobsRead',
  'jobs.manage':'permissions.jobsManage',
  'notifications.read.own':'permissions.notificationsReadOwn',
}

/** New server codes stay visible without inventing their meaning or granting them implicitly. */
export function organizationPermissionLabel(code:string):string|null {
  return Object.prototype.hasOwnProperty.call(labels,code)?t(labels[code]):null
}
