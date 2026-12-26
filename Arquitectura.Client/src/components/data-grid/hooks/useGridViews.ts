import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { gridQueryKeys, scopeGridKey, scopeGridFilters } from '../adapters/query/gridQueryKeys'
import type {
  GridView,
  SaveGridViewRequest,
} from '../types/grid'
import { gridQueryOptions, useGridAdapter, type GridHookOptions } from './gridHookOptions'

export interface UpdateGridViewVariables {
  id: number
  request: SaveGridViewRequest
}

export function useGridViews(tableKey: string, options?: GridHookOptions) {
  const adapter = useGridAdapter(options)

  return useQuery<GridView[]>({
    queryKey: scopeGridKey(adapter.organizationScope, gridQueryKeys.views(tableKey)),
    queryFn: ({ signal }) => adapter.listViews(tableKey, { signal }),
    enabled: (options?.enabled ?? true) && tableKey.trim() !== '',
    ...gridQueryOptions(options),
  })
}

export function useGridView(tableKey: string, id: number, options?: GridHookOptions) {
  const adapter = useGridAdapter(options)

  return useQuery<GridView>({
    queryKey: scopeGridKey(adapter.organizationScope, gridQueryKeys.view(tableKey, id)),
    queryFn: ({ signal }) => adapter.getView(tableKey, id, { signal }),
    enabled: (options?.enabled ?? true) && tableKey.trim() !== '' && id > 0,
    ...gridQueryOptions(options),
  })
}

export function useCreateGridView(tableKey: string, options?: GridHookOptions) {
  const adapter = useGridAdapter(options)
  const queryClient = useQueryClient()

  return useMutation<GridView, Error, SaveGridViewRequest>({
    mutationFn: (request) => adapter.createView(tableKey, request),
    onSuccess: (view) => {
      if (adapter.organizationScope && !adapter.organizationScope.isCurrent()) return
      queryClient.setQueryData(scopeGridKey(adapter.organizationScope, gridQueryKeys.view(tableKey, view.id)), view)
      if (adapter.organizationScope) void queryClient.invalidateQueries(scopeGridFilters(adapter.organizationScope, gridQueryKeys.view(tableKey, view.id)))
      void queryClient.invalidateQueries(scopeGridFilters(adapter.organizationScope, gridQueryKeys.views(tableKey)))
    },
  })
}

export function useUpdateGridView(tableKey: string, options?: GridHookOptions) {
  const adapter = useGridAdapter(options)
  const queryClient = useQueryClient()

  return useMutation<GridView, Error, UpdateGridViewVariables>({
    mutationFn: ({ id, request }) => adapter.updateView(tableKey, id, request),
    onSuccess: (view) => {
      if (adapter.organizationScope && !adapter.organizationScope.isCurrent()) return
      queryClient.setQueryData(scopeGridKey(adapter.organizationScope, gridQueryKeys.view(tableKey, view.id)), view)
      if (adapter.organizationScope) void queryClient.invalidateQueries(scopeGridFilters(adapter.organizationScope, gridQueryKeys.view(tableKey, view.id)))
      void queryClient.invalidateQueries(scopeGridFilters(adapter.organizationScope, gridQueryKeys.views(tableKey)))
    },
  })
}

export function useDeleteGridView(tableKey: string, options?: GridHookOptions) {
  const adapter = useGridAdapter(options)
  const queryClient = useQueryClient()

  return useMutation<void, Error, number>({
    mutationFn: (id) => adapter.deleteView(tableKey, id),
    onSuccess: (_, id) => {
      if (adapter.organizationScope && !adapter.organizationScope.isCurrent()) return
      queryClient.removeQueries(scopeGridFilters(adapter.organizationScope, gridQueryKeys.view(tableKey, id)))
      void queryClient.invalidateQueries(scopeGridFilters(adapter.organizationScope, gridQueryKeys.views(tableKey)))
    },
  })
}

export function useSetDefaultGridView(tableKey: string, options?: GridHookOptions) {
  const adapter = useGridAdapter(options)
  const queryClient = useQueryClient()

  return useMutation<GridView, Error, number>({
    mutationFn: (id) => adapter.setDefaultView(tableKey, id),
    onSuccess: (view) => {
      if (adapter.organizationScope && !adapter.organizationScope.isCurrent()) return
      queryClient.setQueryData(scopeGridKey(adapter.organizationScope, gridQueryKeys.view(tableKey, view.id)), view)
      if (adapter.organizationScope) void queryClient.invalidateQueries(scopeGridFilters(adapter.organizationScope, gridQueryKeys.view(tableKey, view.id)))
      void queryClient.invalidateQueries(scopeGridFilters(adapter.organizationScope, gridQueryKeys.views(tableKey)))
    },
  })
}
