import { organizationRequest, organizationFailure, organizationSuccess, parsePositiveBigintText } from './organizationsApi'
import { runInOrganization, type OrganizationScope } from '@/components/organizations/organizationScope'
import { isVersion } from './labRequestsApi'

export interface DocumentSeries { fiscalYearId: string; prefix: string | null; lastIssued: number; version: string }
export function validSeriesPrefix(value: unknown): value is string {
  return typeof value === 'string' && /^[A-Z0-9][A-Z0-9-]{0,11}$/.test(value)
}
const record = (value: unknown) => typeof value === 'object' && value !== null && !Array.isArray(value)
  ? value as Record<string, unknown> : null

export const documentSeriesApi = {
  series(scope: OrganizationScope, fiscalYearId: string, signal?: AbortSignal, update?: { prefix: string; version: string }) {
    return runInOrganization(scope, async combined => {
      if (!parsePositiveBigintText(fiscalYearId) || !scope.permissions.includes('organizations.roles.manage')
        || (update && (!validSeriesPrefix(update.prefix) || !isVersion(update.version)))) return organizationFailure('invalidRequest')
      const result = await organizationRequest('/' + scope.organizationId + '/document-series/' + fiscalYearId,
        scope.sessionEpoch, combined, update ? { method: 'PUT', body: update } : undefined)
      if (!result.ok) return result
      const row = record(result.value)
      if (!row || row.fiscalYearId !== fiscalYearId || !isVersion(row.version)
        || typeof row.lastIssued !== 'number' || !Number.isInteger(row.lastIssued) || row.lastIssued < 0 || row.lastIssued > 999999
        || (row.prefix === null ? row.lastIssued !== 0 || row.version !== '0000000000000000' : !validSeriesPrefix(row.prefix)))
        return organizationFailure('invalidResponse')
      return organizationSuccess<DocumentSeries>({ fiscalYearId, prefix: row.prefix as string | null,
        version: row.version, lastIssued: row.lastIssued })
    }, signal)
  },
  years(scope: OrganizationScope, signal?: AbortSignal) {
    return runInOrganization(scope, async combined => {
      const result = await organizationRequest('/' + scope.organizationId + '/work-context', scope.sessionEpoch, combined)
      if (!result.ok) return result
      const rows = record(result.value)?.years
      if (!Array.isArray(rows)) return organizationFailure('invalidResponse')
      const years: { id: string; name: string }[] = []
      const ids = new Set<string>()
      for (const raw of rows) {
        const row = record(raw); const id = parsePositiveBigintText(row?.fiscalYearId)
        if (!id || ids.has(id) || typeof row?.name !== 'string' || !row.name.trim()) return organizationFailure('invalidResponse')
        ids.add(id); years.push({ id, name: row.name })
      }
      return organizationSuccess(years)
    }, signal)
  },
}
