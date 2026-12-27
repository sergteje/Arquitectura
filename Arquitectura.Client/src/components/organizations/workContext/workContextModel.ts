import { parsePositiveBigintText } from '@/services/organizationsApi'

export type Branch = { branchId: string; name: string; canUse: boolean }
export type Center = { branchId: string; workCenterId: string; name: string }
export type Year = { fiscalYearId: string; name: string; startsOn: string; endsOn: string }
export type Period = Year & { periodId: string; isClosed: boolean }
export type Draft = { requestId: string; subject: string; version: string }
export type Assignment = {
  requestId: string; branchId: string; workCenterId: string; fiscalYearId: string; periodId: string; documentDate: string
}

export interface WorkContext {
  branches: Branch[]
  centers: Center[]
  years: Year[]
  periods: Period[]
  drafts: Draft[]
  assignments: Assignment[]
}

export type Selection = { branchId: string; workCenterId: string; fiscalYearId: string; periodId: string; documentDate: string }
export const emptySelection: Selection = { branchId: '', workCenterId: '', fiscalYearId: '', periodId: '', documentDate: '' }

export type WorkContextMutation =
  | { action: 'branch'; name: string }
  | { action: 'center'; branchId: string; name: string }
  | { action: 'year'; name: string; startsOn: string; endsOn: string }
  | { action: 'period'; fiscalYearId: string; name: string; startsOn: string; endsOn: string }
  | { action: 'close' | 'reopen'; fiscalYearId: string; periodId: string }
  | { action: 'grant' | 'revoke'; branchId: string; targetUserId: number }
  | ({ action: 'assign'; requestId: string; expectedVersion: string } & Selection)

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function isId(value: unknown): value is string {
  return parsePositiveBigintText(value) !== null
}

function isName(value: unknown): value is string {
  return typeof value === 'string' && value.length > 0
}

export function isDocumentDate(value: unknown): value is string {
  if (typeof value !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(value) || value.startsWith('0000')) return false
  const date = new Date(value + 'T00:00:00.000Z')
  return Number.isFinite(date.getTime()) && date.toISOString().slice(0, 10) === value
}

function isYear(value: unknown): value is Year {
  return isRecord(value) && isId(value.fiscalYearId) && isName(value.name)
    && isDocumentDate(value.startsOn) && isDocumentDate(value.endsOn) && value.startsOn <= value.endsOn
}

/** Decode the complete server projection before rendering any selection or administrative action. */
export function parseWorkContext(value: unknown): WorkContext | null {
  if (!isRecord(value)) return null
  const { branches, centers, years, periods, drafts, assignments } = value
  if (!(Array.isArray(branches) && branches.every((row): row is Branch =>
    isRecord(row) && isId(row.branchId) && isName(row.name) && typeof row.canUse === 'boolean'))
    || !(Array.isArray(centers) && centers.every((row): row is Center =>
      isRecord(row) && isId(row.branchId) && isId(row.workCenterId) && isName(row.name)))
    || !(Array.isArray(years) && years.every(isYear))
    || !(Array.isArray(periods) && periods.every((row): row is Period =>
      isRecord(row) && isId(row.periodId) && typeof row.isClosed === 'boolean' && isYear(row)))
    || !(Array.isArray(drafts) && drafts.every((row): row is Draft =>
      isRecord(row) && isId(row.requestId) && isName(row.subject) && typeof row.version === 'string' && /^[a-f0-9]{16}$/i.test(row.version)))
    || !(Array.isArray(assignments) && assignments.every((row): row is Assignment =>
      isRecord(row) && isId(row.requestId) && isId(row.branchId) && isId(row.workCenterId)
      && isId(row.fiscalYearId) && isId(row.periodId) && isDocumentDate(row.documentDate)))) return null
  return { branches, centers, years, periods, drafts, assignments }
}

/** Client preference only; never authorizes or introduces additional mutation properties. */
export function parseWorkContextSelection(value: unknown): Selection {
  if (!isRecord(value)) return emptySelection
  const { branchId, workCenterId, fiscalYearId, periodId, documentDate } = value
  const optionalId = (id: unknown): id is string => id === '' || isId(id)
  if (!optionalId(branchId) || !optionalId(workCenterId) || !optionalId(fiscalYearId) || !optionalId(periodId)
    || !(documentDate === '' || isDocumentDate(documentDate))) return emptySelection
  return { branchId, workCenterId, fiscalYearId, periodId, documentDate }
}

export function changeSelection(selection: Selection, key: keyof Selection, value: string): Selection {
  return { ...selection, [key]: value,
    ...(key === 'branchId' ? { workCenterId: '' } : key === 'fiscalYearId' ? { periodId: '' } : {}) }
}

export function selectionOptions(context: WorkContext, selection: Selection) {
  const branches = context.branches.filter(branch => branch.canUse)
  const branchAllowed = branches.some(branch => branch.branchId === selection.branchId)
  const yearExists = context.years.some(year => year.fiscalYearId === selection.fiscalYearId)
  const centers = branchAllowed ? context.centers.filter(center => center.branchId === selection.branchId) : []
  const periods = yearExists ? context.periods.filter(period => period.fiscalYearId === selection.fiscalYearId) : []
  const period = periods.find(item => item.periodId === selection.periodId)
  const valid = branchAllowed
    && centers.some(center => center.workCenterId === selection.workCenterId)
    && yearExists
    && Boolean(period && !period.isClosed && isDocumentDate(selection.documentDate)
      && selection.documentDate >= period.startsOn && selection.documentDate <= period.endsOn)
  return { branches, centers, periods, valid }
}
