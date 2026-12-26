import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { gridQueryKeys, scopeGridKey, scopeGridFilters } from '../adapters/query/gridQueryKeys'
import type {
  GridPreferences,
  GridPreferencesEnvelope,
} from '../types/grid'
import { gridQueryOptions, useGridAdapter, type GridHookOptions } from './gridHookOptions'

export interface SaveGridPreferencesVariables {
  expectedRevision: number
  preferences: GridPreferences
  schemaVersion?: 1
}

export function useGridPreferences(tableKey: string, options?: GridHookOptions) {
  const adapter = useGridAdapter(options)

  return useQuery<GridPreferencesEnvelope>({
    queryKey: scopeGridKey(adapter.organizationScope, gridQueryKeys.preferences(tableKey)),
    queryFn: ({ signal }) => adapter.getPreferences(tableKey, { signal }),
    enabled: (options?.enabled ?? true) && tableKey.trim() !== '',
    ...gridQueryOptions(options),
  })
}

export function useSaveGridPreferences(tableKey: string, options?: GridHookOptions) {
  const adapter = useGridAdapter(options)
  const queryClient = useQueryClient()

  return useMutation<GridPreferencesEnvelope, Error, SaveGridPreferencesVariables>({
    mutationFn: (variables) =>
      adapter.savePreferences(tableKey, {
        schemaVersion: variables.schemaVersion ?? 1,
        expectedRevision: variables.expectedRevision,
        preferences: variables.preferences,
      }),
    onSuccess: (data) => {
      if (adapter.organizationScope && !adapter.organizationScope.isCurrent()) return
      queryClient.setQueryData(scopeGridKey(adapter.organizationScope, gridQueryKeys.preferences(tableKey)), data)
      if (adapter.organizationScope) void queryClient.invalidateQueries(scopeGridFilters(adapter.organizationScope, gridQueryKeys.preferences(tableKey)))
    },
  })
}

export function useResetGridPreferences(tableKey: string, options?: GridHookOptions) {
  const adapter = useGridAdapter(options)
  const queryClient = useQueryClient()

  return useMutation<void, Error, void>({
    mutationFn: () => adapter.resetPreferences(tableKey),
    onSuccess: () => {
      if (adapter.organizationScope && !adapter.organizationScope.isCurrent()) return
      void queryClient.invalidateQueries(scopeGridFilters(adapter.organizationScope, gridQueryKeys.preferences(tableKey)))
    },
  })
}
