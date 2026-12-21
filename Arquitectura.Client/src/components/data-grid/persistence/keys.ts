import type { GridPersistenceKeys } from './types'

export function createGridPersistenceKeys(
  userId: number | string,
  tableKey: string,
): GridPersistenceKeys {
  const prefix = `datagrid:v1:${String(userId)}:${tableKey}`
  return {
    definitionKey: `${prefix}:definition`,
    preferencesKey: `${prefix}:preferences`,
  }
}
