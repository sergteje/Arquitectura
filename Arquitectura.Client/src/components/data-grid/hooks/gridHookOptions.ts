import { useUiLocale } from '@/lib/uiText'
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
  useUiLocale()
  const organizationScope = useOptionalOrganizationScope()
  const sessionEpoch = useAuthStore((state) => state.sessionEpoch)
  const sessionAdapter = useMemo(() => new DataTableRestAdapter({
    sessionEpoch, organizationScope: organizationScope ?? undefined,
  }), [sessionEpoch, organizationScope])
  // A supplied adapter must match the verified lease exactly; never fall back to
  // a global adapter from a scoped grid (or vice versa).
  if (options?.adapter && options.adapter.organizationScope !== (organizationScope ?? undefined)) {
    throw new Error('DataTable adapter does not match the grid scope')
  }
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
