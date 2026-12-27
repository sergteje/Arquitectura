import { useLayoutEffect, useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { organizationsApi, organizationFailure, type OrganizationId } from '@/services/organizationsApi'

interface Selection {
  id: OrganizationId
  revision: number
  cancel: AbortController
}
const refreshInterval = 30_000
export type AccessFailure = { status?: number; code?: string; kind?: string }
/**
 * The URL is selection intent, never admission. The active lease is created only
 * after verifying current membership and context for that exact organization.
 * A revoked lease is never automatically reactivated by reappearing membership.
 */
export function useOrganizationNavigation(activeId: OrganizationId | null, epoch: number, userId: number,
  isCurrentSession: (epoch: number) => boolean) {
  const generation = useRef(activeId ? 1 : 0)
  const lifecycle = useRef({ active: true, version: 0 })
  const [selection, setSelection] = useState<Selection | null>(() =>
    activeId ? { id: activeId, revision: 1, cancel: new AbortController() } : null)
  const [accessFailure, setAccessFailure] = useState<AccessFailure | null>(null)
  const memberships = useQuery({
    queryKey: ['organizationMemberships', epoch, userId],
    queryFn: ({ signal }) => organizationsApi.memberships(epoch, signal),
    staleTime: 0,
    refetchOnMount: 'always',
    refetchInterval: refreshInterval,
    refetchOnWindowFocus: 'always',
    refetchOnReconnect: 'always',
    retry: false,
  })
  const membershipList = memberships.data?.ok ? memberships.data.value : []
  const membershipKnown = memberships.isFetchedAfterMount
  const membershipFailed = membershipKnown && (memberships.isError || memberships.data?.ok === false)
  // The composition root keys this controller by organization intent. A route
  // change unmounts the previous scope rather than ever exposing it under the new URL.
  const selected = selection?.id === activeId ? selection : null
  const membership = membershipKnown && !membershipFailed && selected
    ? membershipList.find(item => item.organizationId === selected.id) : undefined

  const resolution = useQuery({
    queryKey: ['organizationContext', epoch, userId, selected?.id, selected?.revision],
    enabled: Boolean(selected && membership && !selected.cancel.signal.aborted),
    staleTime: 0,
    gcTime: 0,
    refetchOnMount: 'always',
    refetchInterval: refreshInterval,
    refetchOnWindowFocus: 'always',
    refetchOnReconnect: 'always',
    retry: false,
    queryFn: ({ signal }) => {
      if (!selected || !membership) return organizationFailure('invalidRequest')
      return organizationsApi.resolve(selected.id, epoch, AbortSignal.any([signal, selected.cancel.signal]))
    },
  })

  useLayoutEffect(() => {
    const state = lifecycle.current
    const version = ++state.version
    state.active = true
    return () => {
      state.active = false
      // StrictMode replays layout effects. A real route unmount invalidates the
      // scope synchronously; abort the selection after excluding that replay.
      queueMicrotask(() => { if (!state.active && state.version === version) selection?.cancel.abort() })
    }
  }, [selection])

  function canSelect(id: OrganizationId) {
    return isCurrentSession(epoch) && membershipKnown && !membershipFailed && membershipList.some(item => item.organizationId === id)
  }

  function retrySelection(id: OrganizationId) {
    if (id !== activeId || !canSelect(id)) return
    selected?.cancel.abort()
    setAccessFailure(null)
    setSelection({ id, revision: ++generation.current, cancel: new AbortController() })
  }

  function refresh() {
    void memberships.refetch()
    if (selected && membership && !selected.cancel.signal.aborted) void resolution.refetch()
  }

  const rejected = Boolean(selected && membershipKnown &&
    (!membership || (resolution.isFetchedAfterMount && (resolution.isError || resolution.data?.ok === false))))
  useLayoutEffect(() => {
    if (rejected) selected?.cancel.abort()
  }, [rejected, selected])

  function invalidateAccess(error?: AccessFailure) {
    if (!selected || !lifecycle.current.active || selected.cancel.signal.aborted || !isCurrentSession(epoch)) return
    selected.cancel.abort()
    setAccessFailure(error ?? { status: 403 })
    void memberships.refetch()
  }

  const context = selected && membership && resolution.isFetchedAfterMount && !resolution.isError && !selected.cancel.signal.aborted && resolution.data?.ok &&
    resolution.data.value.organizationId === activeId && isCurrentSession(epoch)
    ? resolution.data.value : undefined
  const verified = context && selected ? {
    context, epoch, userId, revision: selected.revision,
    selectionSignal: selected.cancel.signal, onAccessDenied: invalidateAccess,
  } : null

  return {
    activeId, membershipList, membershipKnown, membershipFailed, memberships, resolution, refresh,
    canSelect, retrySelection, verified,
    selectionValue: rejected || selected?.cancel.signal.aborted ? '' : membership?.organizationId ?? '',
    denied: Boolean(rejected || accessFailure || selected?.cancel.signal.aborted),
    failure: accessFailure ?? (resolution.data?.ok === false ? resolution.data.error :
      rejected && !membershipFailed && !membership && !resolution.data?.ok ? { status: 403 } : undefined),
    verifying: Boolean(activeId && !context && !rejected && !membershipFailed && !selected?.cancel.signal.aborted),
  }
}

export type OrganizationNavigation = ReturnType<typeof useOrganizationNavigation>

