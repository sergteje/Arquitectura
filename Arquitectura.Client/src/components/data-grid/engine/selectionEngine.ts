import { parsePositiveBigintText } from '@/services/organizationsApi'
import type { GridDefinition, GridRow, GridRowSelectionState } from '../types/grid'
import { asColumnMetadata, getCellValue } from '../utils/values'

export type SelectedExportIdentity = 'safeInteger' | 'int64String'

export function createRowIdGetter(
  rowIdKey = 'Id',
  requireIntegerIdentity: boolean | SelectedExportIdentity = false,
): (row: GridRow, index: number) => string {
  return (row, index) => {
    const value = getCellValue(row, rowIdKey)
    if ((requireIntegerIdentity === true || requireIntegerIdentity === 'safeInteger') && (typeof value !== 'number' || !Number.isSafeInteger(value))) {
      // A fallback index must never masquerade as an exportable database identity.
      return `__unexportable_row_${index}`
    }
    if (requireIntegerIdentity === 'int64String' && parsePositiveBigintText(value) === null) return `__unexportable_row_${index}`
    if (value === null || value === undefined || value === '') {
      return String(index)
    }

    return String(value)
  }
}

/** Only a remote definition declaring one unique, filterable explicit identity can export IDs. */
export function resolveSelectedExportKey(
  definition: GridDefinition | null,
  rowIdKey: string,
  remote: boolean,
): string | null {
  if (!remote || !definition?.capabilities.selection || !definition.capabilities.export) return null
  const optedIn = definition.columns.filter(column => asColumnMetadata(column.metadata).selectedExportKey === true)
  if (optedIn.length !== 1) return null
  const column = optedIn[0]
  const metadata = asColumnMetadata(column.metadata)
  const identity = metadata.selectedExportIdentity
  const supported = identity === 'int64String' ? column.dataType.toLowerCase() === 'string'
    : (identity === undefined || identity === 'safeInteger') && column.dataType.toLowerCase() === 'integer'
  return column.key.toLowerCase() === rowIdKey.toLowerCase()
    && supported
    && column.filterable
    && column.allowedOperators.some(operator => operator.toLowerCase() === 'in')
    ? column.key
    : null
}

export function resolveSelectedExportIdentity(definition: GridDefinition | null, key: string | null): SelectedExportIdentity | null {
  if (!key || !definition) return null
  const column = definition.columns.find(item => item.key === key)
  return asColumnMetadata(column?.metadata).selectedExportIdentity === 'int64String' ? 'int64String' : 'safeInteger'
}

export function getRowId(row: GridRow, index: number, rowIdKey = 'Id'): string {
  return createRowIdGetter(rowIdKey)(row, index)
}

export function selectionToIds(selection: GridRowSelectionState): string[] {
  return Object.entries(selection)
    .filter(([, selected]) => selected === true)
    .map(([id]) => id)
}

export function selectedCount(selection: GridRowSelectionState): number {
  return selectionToIds(selection).length
}

export function isRowSelected(selection: GridRowSelectionState, rowId: string): boolean {
  return selection[rowId] === true
}

export function setRowSelection(
  selection: GridRowSelectionState,
  rowId: string,
  selected: boolean,
): GridRowSelectionState {
  if (selected) {
    return { ...selection, [rowId]: true }
  }

  const next = { ...selection }
  delete next[rowId]
  return next
}

export function toggleRowSelection(
  selection: GridRowSelectionState,
  rowId: string,
): GridRowSelectionState {
  return setRowSelection(selection, rowId, selection[rowId] !== true)
}

export function setRowsSelection(
  selection: GridRowSelectionState,
  rowIds: readonly string[],
  selected: boolean,
): GridRowSelectionState {
  const next: GridRowSelectionState = { ...selection }
  for (const rowId of rowIds) {
    if (selected) {
      next[rowId] = true
    } else {
      delete next[rowId]
    }
  }

  return next
}

export function clearSelection(): GridRowSelectionState {
  return {}
}
