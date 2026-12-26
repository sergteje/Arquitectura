import { currencyScale, parseScaledInteger, calculatePricing } from '@/components/requests/linePricing'
import { runInOrganization, type OrganizationScope } from '@/components/organizations/organizationScope'
import { organizationFailure, organizationRequest, organizationSuccess, parsePositiveBigintText, type OrganizationResult } from './organizationsApi'

export type CustomFieldType = 'text' | 'decimal' | 'boolean' | 'date' | 'enum'
export type CustomValue = string | boolean | null
export interface CustomFieldOption { code: string; label: string }
export interface CustomFieldDefinition { fieldId: string; label: string; type: CustomFieldType; required: boolean; options: CustomFieldOption[]; isActive?: boolean }
export interface CustomFieldSchema { schemaVersion: string; fields: CustomFieldDefinition[] }
export interface CustomFieldValue { fieldId: string; value: CustomValue }
export interface CustomFieldsPayload { schemaVersion: string; values: CustomFieldValue[] }
export type LabRequestState = 'draft' | 'submitted' | 'approved' | 'rejected' | 'executed'
export interface LabRequestActionFlags { canSubmit?: boolean; canApprove?: boolean; canReject?: boolean; canExecute?: boolean }
export interface LabLinePrice { quantityMilli:string; unitPriceMinor:string }
export interface LabPricingInput { currency:string; lines:LabLinePrice[] }
export interface LabPricing { currency:string; totalMinor:string; lines:(LabLinePrice & {lineTotalMinor:string})[] }
export interface LabRequest extends LabRequestActionFlags {
  organizationId: string; requestId: string; subject: string; notes: string | null; state: LabRequestState; version: string;
  createdAtUtc: string; updatedAtUtc: string; documentNumber?: string; lines: {lineNumber: number; text: string}[]; customFields?: CustomFieldsPayload; pricing?:LabPricing
}
export interface SaveLabRequest { subject: string; notes: string | null; lines: string[]; version?: string; customFields?: CustomFieldsPayload; pricing?:LabPricingInput }
export type SaveCustomField = Omit<CustomFieldDefinition, 'fieldId'> & { schemaVersion: string; isActive: boolean }

const types = new Set<CustomFieldType>(['text','decimal','boolean','date','enum'])
function rec(value: unknown): Record<string, unknown> | null { return typeof value === 'object' && value !== null && !Array.isArray(value) ? value as Record<string, unknown> : null }
export function isLabRequestState(value: unknown): value is LabRequestState { return value === 'draft' || value === 'submitted' || value === 'approved' || value === 'rejected' || value === 'executed' }
export function isDocumentNumber(value: unknown): value is string { return typeof value === 'string' && /^[A-Z0-9][A-Z0-9-]{0,11}-[0-9]{6}$/.test(value) && !value.endsWith('-000000') }
export function isVersion(value: unknown): value is string { return typeof value === 'string' && /^[a-f0-9]{16}$/i.test(value) }
function isDateTime(value: unknown): value is string { return typeof value === 'string' && Number.isFinite(Date.parse(value)) }
function nonempty(value: unknown, max: number): value is string { return typeof value === 'string' && value.trim().length > 0 && value.length <= max }
function validValue(value: unknown): value is CustomValue { return value === null || typeof value === 'string' || typeof value === 'boolean' }

export function parseSchema(value: unknown, admin = false): CustomFieldSchema | null {
  const row = rec(value)
  if (!row || !isVersion(row.schemaVersion) || !Array.isArray(row.fields) || row.fields.length > (admin ? 32 : 16)) return null
  const ids = new Set<string>()
  const fields: CustomFieldDefinition[] = []
  for (const raw of row.fields) {
    const field = rec(raw)
    const id = parsePositiveBigintText(field?.fieldId)
    if (!field || !id || ids.has(id) || !nonempty(field.label,120) || typeof field.type !== 'string' || !types.has(field.type as CustomFieldType)
      || typeof field.required !== 'boolean' || (admin && typeof field.isActive !== 'boolean') || !Array.isArray(field.options) || field.options.length > 20) return null
    const options: CustomFieldOption[] = []
    const codes = new Set<string>()
    for (const rawOption of field.options) {
      const option = rec(rawOption)
      if (!option || !nonempty(option.code,32) || !/^[A-Za-z0-9][A-Za-z0-9_-]{0,31}$/.test(option.code) || !nonempty(option.label,120) || codes.has(option.code.toLowerCase())) return null
      codes.add(option.code.toLowerCase()); options.push({code:option.code,label:option.label})
    }
    if (field.type === 'enum' ? options.length === 0 : options.length !== 0) return null
    ids.add(id); fields.push({fieldId:id,label:field.label,type:field.type as CustomFieldType,required:field.required,options,...(admin ? {isActive:field.isActive as boolean} : {})})
  }
  return {schemaVersion:row.schemaVersion,fields}
}

function parseValues(value: unknown): CustomFieldsPayload | null {
  const row = rec(value)
  if (!row || !isVersion(row.schemaVersion) || !Array.isArray(row.values) || row.values.length > 16) return null
  const values: CustomFieldValue[] = []; const ids = new Set<string>()
  for (const raw of row.values) {
    const field = rec(raw); const id = parsePositiveBigintText(field?.fieldId)
    if (!field || !id || ids.has(id) || !validValue(field.value)) return null
    ids.add(id); values.push({fieldId:id,value:field.value})
  }
  return {schemaVersion:row.schemaVersion,values}
}

export function parseLabRequest(value: unknown, scope: OrganizationScope, expectedId?: string): LabRequest | null {
  const row = rec(value)
  const id = parsePositiveBigintText(row?.requestId)
  const notesAllowed = scope.permissions.includes('requests.notes.read')
  if (!row || !id || (expectedId !== undefined && expectedId !== id) || row.organizationId !== scope.organizationId || !nonempty(row.subject,200)
    || !(row.notes === null || (notesAllowed && typeof row.notes === 'string' && row.notes.length <= 1000))
    || !isLabRequestState(row.state) || !isVersion(row.version) || !isDateTime(row.createdAtUtc) || !isDateTime(row.updatedAtUtc)
    || (row.documentNumber != null && !isDocumentNumber(row.documentNumber))
    || !Array.isArray(row.lines) || row.lines.length < 1 || row.lines.length > 50) return null
  const lines: LabRequest['lines'] = []
  for (const raw of row.lines) {
    const line = rec(raw)
    if (!line || line.lineNumber !== lines.length + 1 || !nonempty(line.text,200)) return null
    lines.push({lineNumber:line.lineNumber,text:line.text})
  }
  const customFields = row.customFields == null ? undefined : notesAllowed ? parseValues(row.customFields) : null
  if (customFields === null) return null
  const pricing = row.pricing == null ? undefined : notesAllowed ? parsePricing(row.pricing,lines.length) : null
  if (pricing === null) return null
  const flags: LabRequestActionFlags = {}
  for (const key of ['canSubmit','canApprove','canReject','canExecute'] as const) {
    if (row[key] === undefined) continue
    if (typeof row[key] !== 'boolean') return null
    flags[key] = row[key]
  }
  return {organizationId:scope.organizationId,requestId:id,subject:row.subject,notes:row.notes,state:row.state,version:row.version,
    createdAtUtc:row.createdAtUtc,updatedAtUtc:row.updatedAtUtc,lines,...(isDocumentNumber(row.documentNumber) ? {documentNumber:row.documentNumber} : {}),...(customFields ? {customFields} : {}),...(pricing ? {pricing} : {}),...flags}
}

function parsePricing(value:unknown,lineCount:number):LabPricing|null {
  const row=rec(value)
  if(!row||typeof row.currency!=='string'||currencyScale(row.currency)===undefined||!Array.isArray(row.lines)
    ||row.lines.length!==lineCount||parseScaledInteger(row.totalMinor)===null)return null
  const lines:LabPricing['lines']=[]
  for(const raw of row.lines){
    const line=rec(raw)
    if(!line||typeof line.quantityMilli!=='string'||typeof line.unitPriceMinor!=='string'||typeof line.lineTotalMinor!=='string')return null
    lines.push({quantityMilli:line.quantityMilli,unitPriceMinor:line.unitPriceMinor,lineTotalMinor:line.lineTotalMinor})
  }
  const exact=calculatePricing(row.currency,lines)
  if(!exact||exact.total!==row.totalMinor||lines.some((line,index)=>line.lineTotalMinor!==exact.lines[index]))return null
  return {currency:row.currency,totalMinor:exact.total,lines}
}

export function canWriteRequests(grants:readonly string[]) { return ['requests.read','requests.write','requests.notes.read'].every(code => grants.includes(code)) }
export function canReadCustomFields(grants:readonly string[]) { return grants.includes('requests.notes.read') && (grants.includes('requests.read') || grants.includes('requests.read.own')) }
export function canManageCustomFields(grants:readonly string[]) { return grants.includes('requests.customFields.manage') }

function decode<T>(result: OrganizationResult<unknown>, parser:(value:unknown)=>T|null):OrganizationResult<T> {
  if (!result.ok) return result
  const value = parser(result.value)
  return value === null ? organizationFailure('invalidResponse') : organizationSuccess(value)
}
function path(scope:OrganizationScope) { return `/${scope.organizationId}/lab-requests` }
export const labRequestsApi = {
  get(scope:OrganizationScope,id:string,signal:AbortSignal) {
    if (!parsePositiveBigintText(id)) return Promise.resolve(organizationFailure('invalidRequest'))
    return runInOrganization(scope,async s => decode(await organizationRequest(`${path(scope)}/${id}`,scope.sessionEpoch,s),value=>parseLabRequest(value,scope,id)),signal)
  },
  save(scope:OrganizationScope,id:string|null,body:SaveLabRequest,signal:AbortSignal) {
    if (!canWriteRequests(scope.permissions) || (id!==null && (!parsePositiveBigintText(id) || !isVersion(body.version)))) return Promise.resolve(organizationFailure('invalidRequest'))
    return runInOrganization(scope,async s => decode(await organizationRequest(path(scope)+(id===null?'':`/${id}`),scope.sessionEpoch,s,{method:id===null?'POST':'PUT',body}),value=>{
      const saved=parseLabRequest(value,scope,id??undefined)
      if (!saved || (body.pricing && (!saved.pricing || saved.pricing.currency!==body.pricing.currency ||
        saved.pricing.lines.length!==body.pricing.lines.length || saved.pricing.lines.some((line,index)=>
          line.quantityMilli!==body.pricing!.lines[index].quantityMilli||line.unitPriceMinor!==body.pricing!.lines[index].unitPriceMinor))) || (body.customFields && body.customFields.values.length>0 && saved.customFields?.schemaVersion!==body.customFields.schemaVersion)) return null
      return saved
    }),signal)
  },
  schema(scope:OrganizationScope,signal:AbortSignal,admin=false) {
    if (!(admin?canManageCustomFields(scope.permissions):canReadCustomFields(scope.permissions))) return Promise.resolve(organizationFailure('invalidRequest'))
    return runInOrganization(scope,async s => decode(await organizationRequest(path(scope)+'/custom-fields'+(admin?'/admin':''),scope.sessionEpoch,s),value=>parseSchema(value,admin)),signal)
  },
  saveField(scope:OrganizationScope,id:string|null,body:SaveCustomField,signal:AbortSignal) {
    if (!canManageCustomFields(scope.permissions) || (id!==null&&!parsePositiveBigintText(id)) || !isVersion(body.schemaVersion)) return Promise.resolve(organizationFailure('invalidRequest'))
    return runInOrganization(scope,async s => decode(await organizationRequest(path(scope)+'/custom-fields'+(id===null?'':`/${id}`),scope.sessionEpoch,s,{method:id===null?'POST':'PUT',body}),value=>{
      const row=rec(value); const fieldId=parsePositiveBigintText(row?.fieldId)
      return row&&fieldId&&(!id||fieldId===id)&&isVersion(row.schemaVersion)?{fieldId,schemaVersion:row.schemaVersion}:null
    }),signal)
  },
}

/** Validate exact decimal input without converting to floating point. Server validates independently. */
export function validateCustomValue(field:CustomFieldDefinition,value:CustomValue):boolean {
  if (value===null || (typeof value==='string' && value.trim()==='')) return !field.required
  switch(field.type){
    case 'text': return typeof value==='string'&&value.length<=500
    case 'decimal': return typeof value==='string'&&/^-?(?:0|[1-9]\d{0,13})(?:\.\d{1,4})?$/.test(value)
    case 'boolean': return typeof value==='boolean'
    case 'date': {
      if (typeof value!=='string'||!/^\d{4}-\d{2}-\d{2}$/.test(value)||value.startsWith('0000')) return false
      const parsed=new Date(`${value}T00:00:00.000Z`)
      return Number.isFinite(parsed.getTime())&&parsed.toISOString().slice(0,10)===value
    }
    case 'enum': return typeof value==='string'&&field.options.some(option=>option.code===value)
  }
}
