import type { OrganizationScope } from '@/components/organizations/organizationScope'
import { runInOrganization } from '@/components/organizations/organizationScope'
import { organizationFailure, organizationSuccess, requestSessionResult, type OrganizationResult } from './organizationsApi'

export const MAX_IMPORT_BYTES = 10 * 1024 * 1024
export const MAX_IMPORT_ROWS = 500
const csvType = 'text/csv'
const xlsxType = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'

export interface ImportDocument {
  id: string
  fileName: string
  contentType: string
  sizeBytes: number
  expiresAt: string
}

export interface ImportIssue {
  code: string
  field: string
  severity: 'error' | 'warning'
}

export interface ImportRow {
  rowNumber: number
  worksheet: string | null
  subject: string | null
  notes: string | null
  line: string | null
  issues: ImportIssue[]
}

export interface ImportPreview {
  previewId: string
  sha256Hex: string
  expiresAt: string
  rows: ImportRow[]
  canCommit: boolean
  committedCount: number | null
  committedAt: string | null
}

export interface ImportReceipt {
  previewId: string
  requestCount: number
  committedAt: string
}

/** Combined workflow: upload + preview + commit. Backend independently reauthorizes each. */
export function canImportRequests(permissions: readonly string[]) {
  // LAB-07 makes Notes an independent required write grant.
  return ['documents.write', 'documents.read', 'requests.read', 'requests.write', 'requests.notes.read'].every(code => permissions.includes(code))
}

export function importContentType(fileName: string): string | null {
  const lower = fileName.toLowerCase()
  if (lower.endsWith('.csv')) return csvType
  if (lower.endsWith('.xlsx')) return xlsxType
  return null
}

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value) ? value as Record<string, unknown> : null
}
function guid(value: unknown): value is string {
  return typeof value === 'string' && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)
}
function date(value: unknown): value is string {
  return typeof value === 'string' && Number.isFinite(Date.parse(value))
}
function integer(value: unknown, min: number, max: number): value is number {
  return typeof value === 'number' && Number.isSafeInteger(value) && value >= min && value <= max
}
function nullableText(value: unknown): value is string | null {
  return value === null || typeof value === 'string'
}

function parseDocument(value: unknown): ImportDocument | null {
  const row = record(value)
  if (!row || !guid(row.id) || typeof row.fileName !== 'string' || typeof row.contentType !== 'string'
    || !integer(row.sizeBytes, 1, MAX_IMPORT_BYTES) || !date(row.expiresAt)) return null
  return { id: row.id, fileName: row.fileName, contentType: row.contentType, sizeBytes: row.sizeBytes, expiresAt: row.expiresAt }
}

function parseRow(value: unknown): ImportRow | null {
  const row = record(value)
  if (!row || !integer(row.rowNumber, 1, Number.MAX_SAFE_INTEGER)
    || !nullableText(row.worksheet) || !nullableText(row.subject) || !nullableText(row.notes)
    || !nullableText(row.line) || !Array.isArray(row.issues)) return null
  const issues: ImportIssue[] = []
  for (const value of row.issues) {
    const issue = record(value)
    if (!issue || typeof issue.code !== 'string' || !issue.code.trim() || typeof issue.field !== 'string'
      || (issue.severity !== 'error' && issue.severity !== 'warning')) return null
    issues.push({ code: issue.code, field: issue.field, severity: issue.severity })
  }
  return { rowNumber: row.rowNumber, worksheet: row.worksheet, subject: row.subject, notes: row.notes, line: row.line, issues }
}

function parsePreview(value: unknown, documentId: string): ImportPreview | null {
  const row = record(value)
  if (!row || row.previewId !== documentId || !guid(row.previewId)
    || typeof row.sha256Hex !== 'string' || !/^[0-9a-f]{64}$/i.test(row.sha256Hex)
    || !date(row.expiresAt) || !Array.isArray(row.rows) || row.rows.length > MAX_IMPORT_ROWS
    || typeof row.canCommit !== 'boolean'
    || !(row.committedCount === null || integer(row.committedCount, 1, MAX_IMPORT_ROWS))
    || !(row.committedAt === null || date(row.committedAt))
    || ((row.committedCount === null) !== (row.committedAt === null))
    || (row.canCommit && row.committedCount !== null)) return null
  const rows: ImportRow[] = []
  const numbers = new Set<number>()
  for (const value of row.rows) {
    const parsed = parseRow(value)
    if (!parsed || numbers.has(parsed.rowNumber)) return null
    numbers.add(parsed.rowNumber)
    rows.push(parsed)
  }
  // Reject contradictory server state instead of enabling a commit on invalid rows.
  if (row.canCommit && (rows.length === 0 || rows.some(item => item.issues.some(issue => issue.severity === 'error')))) return null
  return {
    previewId: row.previewId, sha256Hex: row.sha256Hex, expiresAt: row.expiresAt,
    rows, canCommit: row.canCommit, committedCount: row.committedCount, committedAt: row.committedAt,
  }
}

function parseReceipt(value: unknown, previewId: string): ImportReceipt | null {
  const row = record(value)
  if (!row || row.previewId !== previewId || !integer(row.requestCount, 1, MAX_IMPORT_ROWS)
    || !date(row.committedAt)) return null
  return { previewId, requestCount: row.requestCount, committedAt: row.committedAt }
}

function decode<T>(result: OrganizationResult<unknown>, parser: (value: unknown) => T | null): OrganizationResult<T> {
  if (!result.ok) return result
  const value = parser(result.value)
  return value === null ? organizationFailure('invalidResponse') : organizationSuccess(value)
}

function requestPath(scope: OrganizationScope, id: string, action: 'preview' | 'commit') {
  return `/api/organizations/${scope.organizationId}/lab-requests/imports/${id}/${action}`
}

export const requestImportsApi = {
  async upload(scope: OrganizationScope, file: File, signal: AbortSignal): Promise<OrganizationResult<ImportDocument>> {
    const type = importContentType(file.name)
    if (!type || file.size < 1 || file.size > MAX_IMPORT_BYTES) return organizationFailure('invalidRequest')
    return runInOrganization(scope, async combined => decode(await requestSessionResult(
      `/api/documents/${scope.organizationId}?fileName=${encodeURIComponent(file.name)}`,
      scope.sessionEpoch, combined, { method: 'POST', headers: { 'Content-Type': type }, body: file },
    ), parseDocument), signal)
  },

  async preview(scope: OrganizationScope, documentId: string, signal: AbortSignal): Promise<OrganizationResult<ImportPreview>> {
    if (!guid(documentId)) return organizationFailure('invalidRequest')
    return runInOrganization(scope, async combined => decode(await requestSessionResult(
      requestPath(scope, documentId, 'preview'), scope.sessionEpoch, combined, { method: 'POST' },
    ), value => parsePreview(value, documentId)), signal)
  },

  async commit(scope: OrganizationScope, previewId: string, signal: AbortSignal): Promise<OrganizationResult<ImportReceipt>> {
    if (!guid(previewId)) return organizationFailure('invalidRequest')
    // Only the immutable preview identifier is submitted, never a browser row payload.
    return runInOrganization(scope, async combined => decode(await requestSessionResult(
      requestPath(scope, previewId, 'commit'), scope.sessionEpoch, combined, { method: 'POST' },
    ), value => parseReceipt(value, previewId)), signal)
  },
}
