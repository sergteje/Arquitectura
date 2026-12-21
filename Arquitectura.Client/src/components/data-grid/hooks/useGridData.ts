import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { gridQueryKeys } from '../adapters/query/gridQueryKeys'
import type { GridDataResponse, GridQueryRequest, GridRow } from '../types/grid'
import { resolveGridAdapter, type GridHookOptions } from './gridHookOptions'

export function useGridData<TData extends GridRow = GridRow>(
  tableKey: string,
  request: GridQueryRequest,
  options?: GridHookOptions,
) {
  const adapter = resolveGridAdapter(options)

  return useQuery<GridDataResponse<TData>>({
    queryKey: gridQueryKeys.data(tableKey, request),
    queryFn: ({ signal }) => adapter.getData<TData>(tableKey, request, { signal }),
    enabled: (options?.enabled ?? true) && tableKey.trim() !== '',
    placeholderData: keepPreviousData,
    staleTime: options?.staleTime,
    retry: options?.retry,
  })
}
