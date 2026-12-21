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
