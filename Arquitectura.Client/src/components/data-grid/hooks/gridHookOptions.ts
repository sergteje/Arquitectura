import {
  dataTableRestAdapter,
  type DataTableRestAdapter,
} from '../adapters/rest/dataTableRestAdapter'

export interface GridHookOptions {
  adapter?: DataTableRestAdapter
  enabled?: boolean
  staleTime?: number
  retry?: boolean | number
}

export function resolveGridAdapter(options?: GridHookOptions): DataTableRestAdapter {
  return options?.adapter ?? dataTableRestAdapter
}

export function gridQueryOptions(options?: GridHookOptions): {
  staleTime?: number
  retry?: boolean | number
} {
  return {
    ...(options?.staleTime !== undefined ? { staleTime: options.staleTime } : {}),
    ...(options?.retry !== undefined ? { retry: options.retry } : {}),
  }
}
