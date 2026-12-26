import { organizationRequest, organizationFailure, organizationSuccess, parsePositiveBigintText } from './organizationsApi'
import { runInOrganization, type OrganizationScope } from '@/components/organizations/organizationScope'

export type Settings = {
  branchId: string | null
  version: string
  importEnabled: boolean | null
  defaultPageSize: number | null
  effectiveImportEnabled: boolean
  effectiveDefaultPageSize: number
}
export type SettingsUpdate = Pick<Settings, 'version' | 'importEnabled' | 'defaultPageSize'>
const record = (value: unknown) => typeof value === 'object' && value !== null && !Array.isArray(value)
  ? value as Record<string, unknown> : null
const validSize = (value: unknown): value is number =>
  typeof value === 'number' && Number.isInteger(value) && value >= 10 && value <= 100

export const organizationSettingsApi = {
  fetch(scope: OrganizationScope, branchId: string | null, signal?: AbortSignal, update?: SettingsUpdate) {
    return runInOrganization(scope, async combined => {
      if (branchId !== null && !parsePositiveBigintText(branchId)) return organizationFailure('invalidRequest')
      const result = await organizationRequest('/' + scope.organizationId + '/settings' + (branchId ? '?branchId=' + branchId : ''),
        scope.sessionEpoch, combined, update ? { method: 'PUT', body: update } : undefined)
      if (!result.ok) return result
      const row = record(result.value)
      if (!row || row.branchId !== branchId || typeof row.version !== 'string' || !/^[0-9A-F]{16}$/.test(row.version)
        || (row.importEnabled !== null && typeof row.importEnabled !== 'boolean')
        || (row.defaultPageSize !== null && !validSize(row.defaultPageSize))
        || typeof row.effectiveImportEnabled !== 'boolean' || !validSize(row.effectiveDefaultPageSize)
        || (row.importEnabled !== null && row.importEnabled !== row.effectiveImportEnabled)
        || (row.defaultPageSize !== null && row.defaultPageSize !== row.effectiveDefaultPageSize)) return organizationFailure('invalidResponse')
      return organizationSuccess<Settings>({ branchId, version: row.version, importEnabled: row.importEnabled,
        defaultPageSize: row.defaultPageSize, effectiveImportEnabled: row.effectiveImportEnabled, effectiveDefaultPageSize: row.effectiveDefaultPageSize })
    }, signal)
  },
  branches(scope: OrganizationScope, signal?: AbortSignal) {
    return runInOrganization(scope, async combined => {
      const result = await organizationRequest('/' + scope.organizationId + '/work-context', scope.sessionEpoch, combined)
      if (!result.ok) return result
      const rows = record(result.value)?.branches
      if (!Array.isArray(rows)) return organizationFailure('invalidResponse')
      const branches: { id: string; name: string }[] = []
      const ids = new Set<string>()
      for (const raw of rows) {
        const row = record(raw)
        const id = parsePositiveBigintText(row?.branchId)
        if (!id || typeof row?.name !== 'string' || !row.name.trim() || typeof row.canUse !== 'boolean' || ids.has(id))
          return organizationFailure('invalidResponse')
        ids.add(id)
        if (row.canUse) branches.push({ id, name: row.name })
      }
      return organizationSuccess(branches)
    }, signal)
  },
}
