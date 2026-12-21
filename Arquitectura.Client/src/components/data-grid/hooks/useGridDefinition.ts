import { useQuery } from '@tanstack/react-query'
import { gridQueryKeys } from '../adapters/query/gridQueryKeys'
import type { GridDefinition } from '../types/grid'
import { resolveGridAdapter, type GridHookOptions } from './gridHookOptions'

export function useGridDefinition(tableKey: string, options?: GridHookOptions) {
  const adapter = resolveGridAdapter(options)

  return useQuery<GridDefinition>({
    queryKey: gridQueryKeys.definition(tableKey),
    queryFn: ({ signal }) => adapter.getDefinition(tableKey, { signal }),
    enabled: (options?.enabled ?? true) && tableKey.trim() !== '',
    staleTime: options?.staleTime,
    retry: options?.retry,
  })
}
