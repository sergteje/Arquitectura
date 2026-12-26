import { useQuery } from '@tanstack/react-query'
import { gridQueryKeys, scopeGridKey } from '../adapters/query/gridQueryKeys'
import type { GridDataResponse, GridQueryRequest, GridRow } from '../types/grid'
import { gridQueryOptions, useGridAdapter, type GridHookOptions } from './gridHookOptions'

export function useGridData<TData extends GridRow = GridRow>(
  tableKey: string,
  request: GridQueryRequest,
  options?: GridHookOptions,
) {
  const adapter = useGridAdapter(options)

  return useQuery<GridDataResponse<TData>>({
    queryKey: scopeGridKey(adapter.organizationScope, gridQueryKeys.data(tableKey, request)),
    queryFn: ({ signal }) => adapter.getData<TData>(tableKey, request, { signal }),
    enabled: (options?.enabled ?? true) && tableKey.trim() !== '',
    // Existing rows may be kept during ordinary paging, but a different grouping
    // interprets the same objects with different key columns. Rendering those
    // stale objects would produce duplicate group identities and orphan DOM rows.
    placeholderData: adapter.organizationScope ? undefined : (previous, previousQuery) => {
      const previousKey = previousQuery?.queryKey
      const previousRequest = previousKey?.[3] as GridQueryRequest | undefined
      return previousKey?.[1] === tableKey && previousRequest
        && JSON.stringify(previousRequest.groupBy ?? []) === JSON.stringify(request.groupBy ?? [])
        && JSON.stringify(previousRequest.groupPath ?? []) === JSON.stringify(request.groupPath ?? [])
        ? previous : undefined
    },
    ...gridQueryOptions(options),
  })
}
