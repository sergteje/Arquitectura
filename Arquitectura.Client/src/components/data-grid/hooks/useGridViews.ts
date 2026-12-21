import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { gridQueryKeys } from '../adapters/query/gridQueryKeys'
import type {
  GridView,
  SaveGridViewRequest,
} from '../types/grid'
import { resolveGridAdapter, type GridHookOptions } from './gridHookOptions'

export interface UpdateGridViewVariables {
  id: number
  request: SaveGridViewRequest
}

export function useGridViews(tableKey: string, options?: GridHookOptions) {
  const adapter = resolveGridAdapter(options)

  return useQuery<GridView[]>({
    queryKey: gridQueryKeys.views(tableKey),
    queryFn: ({ signal }) => adapter.listViews(tableKey, { signal }),
    enabled: (options?.enabled ?? true) && tableKey.trim() !== '',
    staleTime: options?.staleTime,
    retry: options?.retry,
  })
}

export function useGridView(tableKey: string, id: number, options?: GridHookOptions) {
  const adapter = resolveGridAdapter(options)

  return useQuery<GridView>({
    queryKey: gridQueryKeys.view(tableKey, id),
    queryFn: ({ signal }) => adapter.getView(tableKey, id, { signal }),
    enabled: (options?.enabled ?? true) && tableKey.trim() !== '' && id > 0,
    staleTime: options?.staleTime,
    retry: options?.retry,
  })
}

export function useCreateGridView(tableKey: string, options?: GridHookOptions) {
  const adapter = resolveGridAdapter(options)
  const queryClient = useQueryClient()

  return useMutation<GridView, Error, SaveGridViewRequest>({
    mutationFn: (request) => adapter.createView(tableKey, request),
    onSuccess: (view) => {
      queryClient.setQueryData(gridQueryKeys.view(tableKey, view.id), view)
      void queryClient.invalidateQueries({ queryKey: gridQueryKeys.views(tableKey) })
    },
  })
}

export function useUpdateGridView(tableKey: string, options?: GridHookOptions) {
  const adapter = resolveGridAdapter(options)
  const queryClient = useQueryClient()

  return useMutation<GridView, Error, UpdateGridViewVariables>({
    mutationFn: ({ id, request }) => adapter.updateView(tableKey, id, request),
    onSuccess: (view) => {
      queryClient.setQueryData(gridQueryKeys.view(tableKey, view.id), view)
      void queryClient.invalidateQueries({ queryKey: gridQueryKeys.views(tableKey) })
    },
  })
}

export function useDeleteGridView(tableKey: string, options?: GridHookOptions) {
  const adapter = resolveGridAdapter(options)
  const queryClient = useQueryClient()

  return useMutation<void, Error, number>({
    mutationFn: (id) => adapter.deleteView(tableKey, id),
    onSuccess: (_, id) => {
      queryClient.removeQueries({ queryKey: gridQueryKeys.view(tableKey, id) })
      void queryClient.invalidateQueries({ queryKey: gridQueryKeys.views(tableKey) })
    },
  })
}

export function useSetDefaultGridView(tableKey: string, options?: GridHookOptions) {
  const adapter = resolveGridAdapter(options)
  const queryClient = useQueryClient()

  return useMutation<GridView, Error, number>({
    mutationFn: (id) => adapter.setDefaultView(tableKey, id),
    onSuccess: (view) => {
      queryClient.setQueryData(gridQueryKeys.view(tableKey, view.id), view)
      void queryClient.invalidateQueries({ queryKey: gridQueryKeys.views(tableKey) })
    },
  })
}
