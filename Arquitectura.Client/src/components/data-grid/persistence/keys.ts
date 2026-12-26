import type { OrganizationId } from '@/services/organizationsApi'
import type { GridPersistenceKeys } from './types'

export interface OrganizationPersistencePartition {
  sessionEpoch: number
  grantFingerprint: string
}

export function organizationPartitionKey(partition: OrganizationPersistencePartition) {
  return `epoch:${partition.sessionEpoch}:grants:${partition.grantFingerprint}`
}

export function gridPersistencePrefix(userId: number | string, tableKey: string, organizationId?: OrganizationId, partition?: OrganizationPersistencePartition) {
  // Existing global tables retain their exact storage/channel identity.
  if (!organizationId) return `datagrid:v1:${String(userId)}:${tableKey}`
  const scope = partition ? ':' + organizationPartitionKey(partition) : ''
  return `datagrid:v2:organization:${encodeURIComponent(String(userId))}:${encodeURIComponent(organizationId)}${scope}:${encodeURIComponent(tableKey)}`
}

export function createGridPersistenceKeys(userId: number | string, tableKey: string): GridPersistenceKeys
export function createGridPersistenceKeys(userId: number | string, tableKey: string, organizationId: OrganizationId, partition: OrganizationPersistencePartition): GridPersistenceKeys
export function createGridPersistenceKeys(
  userId: number | string,
  tableKey: string,
  organizationId?: OrganizationId,
  partition?: OrganizationPersistencePartition,
): GridPersistenceKeys {
  const prefix = gridPersistencePrefix(userId, tableKey, organizationId, partition)
  return {
    definitionKey: `${prefix}:definition`,
    preferencesKey: `${prefix}:preferences`,
  }
}
