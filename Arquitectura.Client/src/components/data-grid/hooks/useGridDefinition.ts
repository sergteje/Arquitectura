import { useUiLocale } from '@/lib/uiText'
import { useQuery } from '@tanstack/react-query'
import { gridQueryKeys, scopeGridKey } from '../adapters/query/gridQueryKeys'
import type { GridDefinition } from '../types/grid'
import { gridQueryOptions, useGridAdapter, type GridHookOptions } from './gridHookOptions'

export function useGridDefinition(tableKey: string, options?: GridHookOptions) {
  const locale = useUiLocale()
  const adapter = useGridAdapter(options)

  return useQuery<GridDefinition>({
    queryKey: scopeGridKey(adapter.organizationScope, gridQueryKeys.definition(tableKey, locale)),
    queryFn: ({ signal }) => adapter.getDefinition(tableKey, { signal }),
    enabled: (options?.enabled ?? true) && tableKey.trim() !== '',
    ...gridQueryOptions(options),
  })
}
