import { functionalUpdate, type PaginationState, type Updater } from '@tanstack/react-table'

export interface GridPagination {
  page: number
  pageSize: number
}

export function paginationFromQuery(query: GridPagination): PaginationState {
  return {
    pageIndex: Math.max(0, query.page - 1),
    pageSize: Math.max(1, query.pageSize),
  }
}

export function paginationToQuery(pagination: PaginationState): GridPagination {
  return {
    page: Math.max(1, pagination.pageIndex + 1),
    pageSize: Math.max(1, pagination.pageSize),
  }
}

export function applyPaginationUpdater(
  current: GridPagination,
  updater: Updater<PaginationState>,
): GridPagination {
  const next = functionalUpdate(updater, paginationFromQuery(current))
  return paginationToQuery(next)
}

export function totalPages(totalCount: number, pageSize: number): number {
  if (totalCount <= 0 || pageSize <= 0) {
    return 0
  }

  return Math.ceil(totalCount / pageSize)
}

export function clampPage(page: number, totalPagesValue: number): number {
  if (totalPagesValue <= 0) {
    return 1
  }

  return Math.min(Math.max(1, page), totalPagesValue)
}

export function canGoNext(page: number, totalPagesValue: number): boolean {
  return totalPagesValue > 0 && page < totalPagesValue
}

export function canGoPrevious(page: number): boolean {
  return page > 1
}
