import { functionalUpdate, type SortingState, type Updater } from '@tanstack/react-table'
import type { GridSortEntry } from '../types/grid'

export function sortingFromQuery(sorting: readonly GridSortEntry[]): SortingState {
  return sorting.map((entry) => ({ id: entry.id, desc: entry.desc }))
}

export function sortingToQuery(sorting: readonly { id: string; desc: boolean }[]): GridSortEntry[] {
  return sorting.map((entry) => ({ id: entry.id, desc: entry.desc }))
}

export function applySortingUpdater(
  current: readonly GridSortEntry[],
  updater: Updater<SortingState>,
): GridSortEntry[] {
  const next = functionalUpdate(updater, sortingFromQuery(current))
  return sortingToQuery(next)
}

export interface ToggleSortOptions {
  multi?: boolean
  enableSortingRemoval?: boolean
}

export function toggleSortEntry(
  current: readonly GridSortEntry[],
  columnKey: string,
  options: ToggleSortOptions = {},
): GridSortEntry[] {
  const enableRemoval = options.enableSortingRemoval ?? true
  const existing = current.find((entry) => entry.id === columnKey)

  if (!existing) {
    const base = options.multi ? current : []
    return [...base, { id: columnKey, desc: false }]
  }

  if (!existing.desc) {
    return current.map((entry) =>
      entry.id === columnKey ? { id: entry.id, desc: true } : entry,
    )
  }

  if (enableRemoval) {
    return current.filter((entry) => entry.id !== columnKey)
  }

  return current.map((entry) =>
    entry.id === columnKey ? { id: entry.id, desc: false } : entry,
  )
}

export function setSortEntry(
  current: readonly GridSortEntry[],
  columnKey: string,
  desc: boolean,
  multi = false,
): GridSortEntry[] {
  const base = multi ? current.filter((entry) => entry.id !== columnKey) : []
  return [...base, { id: columnKey, desc }]
}
