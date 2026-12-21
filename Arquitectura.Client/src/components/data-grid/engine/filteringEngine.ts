import { functionalUpdate, type Updater } from '@tanstack/react-table'
import type { GridFilterEntry } from '../types/grid'

export function addOrUpdateFilter(
  filters: readonly GridFilterEntry[],
  entry: GridFilterEntry,
): GridFilterEntry[] {
  const existingIndex = filters.findIndex((filter) => filter.id === entry.id)
  if (existingIndex === -1) {
    return [...filters, entry]
  }

  return filters.map((filter, index) => (index === existingIndex ? entry : filter))
}

export function applyFiltersUpdater(
  current: readonly GridFilterEntry[],
  updater: Updater<GridFilterEntry[]>,
): GridFilterEntry[] {
  return functionalUpdate(updater, [...current])
}

export function removeFilter(
  filters: readonly GridFilterEntry[],
  id: string,
): GridFilterEntry[] {
  return filters.filter((filter) => filter.id !== id)
}

export function clearFilters(): GridFilterEntry[] {
  return []
}

export function hasActiveFilters(filters: readonly GridFilterEntry[]): boolean {
  return filters.length > 0
}

export function activeFilterCount(filters: readonly GridFilterEntry[]): number {
  return filters.length
}
