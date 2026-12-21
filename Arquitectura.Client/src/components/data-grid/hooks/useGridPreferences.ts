import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { gridQueryKeys } from '../adapters/query/gridQueryKeys'
import type {
  GridPreferences,
  GridPreferencesEnvelope,
} from '../types/grid'
import { resolveGridAdapter, type GridHookOptions } from './gridHookOptions'

export interface SaveGridPreferencesVariables {
  expectedRevision: number
  preferences: GridPreferences
  schemaVersion?: 1
}

export function useGridPreferences(tableKey: string, options?: GridHookOptions) {
  const adapter = resolveGridAdapter(options)

  return useQuery<GridPreferencesEnvelope>({
    queryKey: gridQueryKeys.preferences(tableKey),
    queryFn: ({ signal }) => adapter.getPreferences(tableKey, { signal }),
    enabled: (options?.enabled ?? true) && tableKey.trim() !== '',
    staleTime: options?.staleTime,
    retry: options?.retry,
  })
}

export function useSaveGridPreferences(tableKey: string, options?: GridHookOptions) {
  const adapter = resolveGridAdapter(options)
  const queryClient = useQueryClient()

  return useMutation<GridPreferencesEnvelope, Error, SaveGridPreferencesVariables>({
    mutationFn: (variables) =>
      adapter.savePreferences(tableKey, {
        schemaVersion: variables.schemaVersion ?? 1,
        expectedRevision: variables.expectedRevision,
        preferences: variables.preferences,
      }),
    onSuccess: (data) => {
      queryClient.setQueryData(gridQueryKeys.preferences(tableKey), data)
    },
  })
}

export function useResetGridPreferences(tableKey: string, options?: GridHookOptions) {
  const adapter = resolveGridAdapter(options)
  const queryClient = useQueryClient()

  return useMutation<void, Error, void>({
    mutationFn: () => adapter.resetPreferences(tableKey),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: gridQueryKeys.preferences(tableKey) })
    },
  })
}
