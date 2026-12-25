import { useMutation, useQuery } from '@tanstack/react-query'
import { gridQueryKeys } from '../adapters/query/gridQueryKeys'
import type {
  GridExportRequest,
  GridExportResponse,
  GridExportStatus,
} from '../types/grid'
import { gridQueryOptions, resolveGridAdapter, type GridHookOptions } from './gridHookOptions'

export function useCreateGridExport(tableKey: string, options?: GridHookOptions) {
  const adapter = resolveGridAdapter(options)

  return useMutation<GridExportResponse, Error, GridExportRequest>({
    mutationFn: (request) => adapter.createExport(tableKey, request),
  })
}

export function useGridExportStatus(
  tableKey: string,
  requestId: string,
  options?: GridHookOptions,
) {
  const adapter = resolveGridAdapter(options)

  return useQuery<GridExportStatus>({
    queryKey: gridQueryKeys.exportStatus(tableKey, requestId),
    queryFn: ({ signal }) => adapter.getExportStatus(requestId, { signal }),
    enabled: (options?.enabled ?? true) && tableKey.trim() !== '' && requestId.trim() !== '',
    // Retry a failed GET, then pause polling and let the user retry the same request.
    retry: 2,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    refetchInterval: (query) => {
      if (query.state.status === 'error') return false
      const status = query.state.data?.status
      return status === 'Pending' || status === 'Processing' ? 1000 : false
    },
    ...gridQueryOptions(options),
  })
}
