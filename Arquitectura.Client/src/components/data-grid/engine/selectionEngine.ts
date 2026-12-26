import type { GridDefinition, GridRow, GridRowSelectionState } from '../types/grid'
import { asColumnMetadata, getCellValue } from '../utils/values'

export function createRowIdGetter(
  rowIdKey = 'Id',
  requireIntegerIdentity = false,
): (row: GridRow, index: number) => string {
  return (row, index) => {
    const value = getCellValue(row, rowIdKey)
    if (requireIntegerIdentity && (typeof value !== 'number' || !Number.isSafeInteger(value))) {
      // A fallback index must never masquerade as an exportable database identity.
      return `__unexportable_row_${index}`
    }
    if (value === null || value === undefined || value === '') {
      return String(index)
    }

    return String(value)
  }
}

/** Only a remote definition declaring one unique, filterable integer key can export explicit IDs. */
export function resolveSelectedExportKey(
  definition: GridDefinition | null,
  rowIdKey: string,
  remote: boolean,
): string | null {
  if (!remote || !definition?.capabilities.selection || !definition.capabilities.export) return null
  const optedIn = definition.columns.filter(column => asColumnMetadata(column.metadata).selectedExportKey === true)
  if (optedIn.length !== 1) return null
  const column = optedIn[0]
  return column.key.toLowerCase() === rowIdKey.toLowerCase()
    && column.dataType.toLowerCase() === 'integer'
    && column.filterable
    && column.allowedOperators.some(operator => operator.toLowerCase() === 'in')
    ? column.key
    : null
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
