import { useMemo } from 'react'
import { useOptionalOrganizationScope } from '@/components/organizations/organizationScope'
import { useAuthStore } from '@/stores/authStore'
import {
  dataTableRestAdapter,
  DataTableRestAdapter,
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

export function useGridAdapter(options?: GridHookOptions): DataTableRestAdapter {
  const organizationScope = useOptionalOrganizationScope()
  const sessionEpoch = useAuthStore((state) => state.sessionEpoch)
  const sessionAdapter = useMemo(() => new DataTableRestAdapter({ sessionEpoch }), [sessionEpoch])
  // Existing DataTable routes are global, never infer an organization from the UI.
  if (organizationScope) throw new Error('Organization-scoped DataTable endpoints are not implemented')
  return options?.adapter ?? sessionAdapter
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
