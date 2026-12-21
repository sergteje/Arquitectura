import type { GridRow, GridRowSelectionState } from '../types/grid'
import { getCellValue } from '../utils/values'

export function createRowIdGetter(
  rowIdKey = 'Id',
): (row: GridRow, index: number) => string {
  return (row, index) => {
    const value = getCellValue(row, rowIdKey)
    if (value === null || value === undefined || value === '') {
      return String(index)
    }

    return String(value)
  }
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
