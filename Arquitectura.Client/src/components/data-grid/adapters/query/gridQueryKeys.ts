import { organizationQueryKey, type OrganizationScope } from '@/components/organizations/organizationScope'
import type { QueryKey, QueryFilters } from '@tanstack/react-query'
import { uiLocale, type UiLocale } from '@/lib/uiText'
import type { GridQueryRequest } from '../../types/grid'

export const gridQueryKeys = {
  all: (tableKey: string) => ['grids', tableKey] as const,
  definition: (tableKey: string, locale: UiLocale = uiLocale) => ['grids', tableKey, 'definition', locale] as const,
  data: (tableKey: string, request: GridQueryRequest) =>
    ['grids', tableKey, 'data', request] as const,
  groupDetails: (tableKey: string, request: GridQueryRequest) =>
    ['grids', tableKey, 'data', 'groupDetails', request] as const,
  preferences: (tableKey: string) => ['grids', tableKey, 'preferences'] as const,
  views: (tableKey: string) => ['grids', tableKey, 'views'] as const,
  view: (tableKey: string, id: number) => ['grids', tableKey, 'views', id] as const,
  exportStatus: (tableKey: string, requestId: string) =>
    ['grids', tableKey, 'exports', requestId] as const,
}

/** Keep global keys unchanged; scope every query and mutation key under the verified lease. */
export function scopeGridKey(scope: OrganizationScope | undefined, key: QueryKey): QueryKey {
  return scope ? organizationQueryKey(scope, key) : key
}

/** Invalidate all locale variants of the same scoped resource without touching another lease. */
export function scopeGridFilters(scope: OrganizationScope | undefined, key: QueryKey): QueryFilters {
  if (!scope) return { queryKey: key }
  const prefix = organizationQueryKey(scope, []).slice(0, -1)
  return {
    queryKey: prefix,
    predicate: query => key.every((part, index) => JSON.stringify(part) === JSON.stringify(query.queryKey[prefix.length + 1 + index])),
  }
}
