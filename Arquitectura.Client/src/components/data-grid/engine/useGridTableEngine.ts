import { useMemo } from 'react'
import {
  useTable,
  type ReactTable,
  type RowSelectionState,
} from '@tanstack/react-table'
import type { GridDataResponse, GridRow, GridRowSelectionState, GridSortEntry } from '../types/grid'
import type { GridQueryState, GridSelectionState, GridVisualState } from '../core/state'
import { createTanStackColumns } from './columnEngine'
import { gridFeatures, type GridTableFeatures } from './gridFeatures'
import { paginationFromQuery, paginationToQuery, type GridPagination } from './paginationEngine'
import { applySortingUpdater, sortingFromQuery } from './sortingEngine'
import { createRowIdGetter } from './selectionEngine'

export interface UseGridTableEngineOptions<TData extends GridRow = GridRow> {
  definition: import('../types/grid').GridDefinition | null
  data: GridDataResponse<TData> | null
  query: GridQueryState
  visual: GridVisualState
  selection: GridSelectionState
  rowIdKey?: string
  rowIdResolver?: (row: TData, index: number) => string
  onSortingChange?: (sorting: GridSortEntry[]) => void
  onPaginationChange?: (pagination: GridPagination) => void
  onRowSelectionChange?: (selection: GridRowSelectionState) => void
  onColumnVisibilityChange?: (visibility: Record<string, boolean>) => void
  onColumnOrderChange?: (order: string[]) => void
  onColumnSizingChange?: (sizing: Record<string, number>) => void
  onColumnPinningChange?: (pinning: { left: string[]; right: string[] }) => void
}

/**
 * Internal TanStack Table wrapper for the server-driven grid. It keeps sorting, filtering and
 * pagination manual and exposes only plain grid state through callbacks.
 */
export function useGridTableEngine<TData extends GridRow = GridRow>(
  options: UseGridTableEngineOptions<TData>,
): ReactTable<GridTableFeatures, TData> {
  const {
    definition,
    data,
    query,
    visual,
    selection,
    rowIdKey = 'Id',
    rowIdResolver,
    onSortingChange,
    onPaginationChange,
    onRowSelectionChange,
    onColumnVisibilityChange,
    onColumnOrderChange,
    onColumnSizingChange,
    onColumnPinningChange,
  } = options

  const columns = useMemo(
    () => (definition ? createTanStackColumns<TData>(definition) : []),
    [definition],
  )
  const getRowId = useMemo(
    () => rowIdResolver ?? createRowIdGetter(rowIdKey),
    [rowIdResolver, rowIdKey],
  )

  return useTable<GridTableFeatures, TData>(
    {
      features: gridFeatures,
      columns,
      data: data?.items ?? [],
      rowCount: data?.totalCount ?? 0,
      getRowId,
      manualSorting: true,
      manualFiltering: true,
      manualPagination: true,
      enableRowSelection: true,
      state: {
        sorting: sortingFromQuery(query.sorting),
        columnVisibility: visual.columnVisibility,
        columnOrder: visual.columnOrder,
        columnSizing: visual.columnSizing,
        columnPinning: {
          start: visual.columnPinning.left,
          end: visual.columnPinning.right,
        },
        rowSelection: selection.rowSelection,
        pagination: paginationFromQuery(query),
      },
      onSortingChange: (updater) => onSortingChange?.(applySortingUpdater(query.sorting, updater)),
      onPaginationChange: (updater) =>
        onPaginationChange?.(
          typeof updater === 'function'
            ? paginationToQuery(updater(paginationFromQuery(query)))
            : paginationToQuery(updater),
        ),
      onRowSelectionChange: (updater) => {
        if (!onRowSelectionChange) return
        const current: RowSelectionState = selection.rowSelection
        onRowSelectionChange(typeof updater === 'function' ? updater(current) : updater)
      },
      onColumnVisibilityChange: (updater) => {
        if (!onColumnVisibilityChange) return
        const current = visual.columnVisibility
        onColumnVisibilityChange(typeof updater === 'function' ? updater(current) : updater)
      },
      onColumnOrderChange: (updater) => {
        if (!onColumnOrderChange) return
        const current = visual.columnOrder
        onColumnOrderChange(typeof updater === 'function' ? updater(current) : updater)
      },
      onColumnSizingChange: (updater) => {
        if (!onColumnSizingChange) return
        const current = visual.columnSizing
        onColumnSizingChange(typeof updater === 'function' ? updater(current) : updater)
      },
      onColumnPinningChange: (updater) => {
        if (!onColumnPinningChange) return
        const current = {
          start: visual.columnPinning.left,
          end: visual.columnPinning.right,
        }
        const next = typeof updater === 'function' ? updater(current) : updater
        onColumnPinningChange({
          left: next.start ?? [],
          right: next.end ?? [],
        })
      },
    },
  )
}
