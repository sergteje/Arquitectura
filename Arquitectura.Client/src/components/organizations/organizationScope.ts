import { uiLocale, useUiLocale, type UiLocale } from '@/lib/uiText'
import { createContext, useContext, useLayoutEffect, useRef, useState } from 'react'
import { useQuery, type QueryFilters, type QueryKey } from '@tanstack/react-query'
import type { OrganizationId } from '@/services/organizationsApi'

/** A UI lease, never an authorization grant. Protected server requests must authorize independently. */
export interface OrganizationScope {
  organizationId: OrganizationId
  userId: number
  sessionEpoch: number
  revision: number
  permissions: readonly string[]
  signal: AbortSignal
  isCurrent: () => boolean
  assertCurrent: () => void
  invalidateAccess: (error?: { status?: number; code?: string }) => void
}

export const OrganizationScopeContext = createContext<OrganizationScope | null>(null)

export function useOptionalOrganizationScope() {
  return useContext(OrganizationScopeContext)
}

export function useOrganizationScope(): OrganizationScope {
  const scope = useOptionalOrganizationScope()
  if (!scope) throw new Error('Verified organization scope required')
  return scope
}

export function organizationQueryKey(scope: OrganizationScope, key: QueryKey, locale: UiLocale = uiLocale) {
  return ['organization', scope.sessionEpoch, scope.userId, scope.organizationId, scope.revision, scope.permissions, locale, ...key] as const
}

/** Invalidate a resource prefix in every locale for exactly this lease.
 * TanStack's prefix match is partial even for the grants array; require the full identity. */
export function organizationQueryFilters(scope: OrganizationScope, key: QueryKey): QueryFilters {
  const prefix = organizationQueryKey(scope, []).slice(0, -1)
  const identity = JSON.stringify(prefix)
  return {
    queryKey: prefix,
    predicate: ({ queryKey }) =>
      JSON.stringify(queryKey.slice(0, prefix.length)) === identity
      && queryKey.length >= prefix.length + 1 + key.length
      && key.every((part, index) => JSON.stringify(part) === JSON.stringify(queryKey[prefix.length + 1 + index])),
  }
}

/** Exclusive, cancellable UI operation; the caller owns business Results and notices. */
export function useScopedOperation(scope: OrganizationScope) {
  const mountedScope = useRef<OrganizationScope | null>(null)
  const active = useRef<{ controller: AbortController; signal: AbortSignal } | null>(null)
  const [pendingFor, setPendingFor] = useState<OrganizationScope | null>(null)
  useLayoutEffect(() => {
    mountedScope.current = scope
    return () => {
      mountedScope.current = null
      active.current?.controller.abort()
      active.current = null
    }
  }, [scope])

  function start(): AbortSignal | undefined {
    if (mountedScope.current !== scope || active.current || !scope.isCurrent()) return
    const controller = new AbortController()
    const signal = AbortSignal.any([controller.signal, scope.signal])
    active.current = { controller, signal }
    setPendingFor(scope)
    return signal
  }

  function current(signal: AbortSignal) {
    return mountedScope.current === scope && active.current?.signal === signal
      && scope.isCurrent() && !signal.aborted
  }

  /** Release only the operation that acquired the slot; report whether UI updates remain safe. */
  function finish(signal: AbortSignal) {
    if (active.current?.signal !== signal) return false
    const live = current(signal)
    active.current = null
    if (live) setPendingFor(null)
    return live
  }

  return { start, current, finish, pending: pendingFor === scope }
}

type ExpectedBusinessForbidden = 'LAB_REQUEST_SEPARATION_REQUIRED'

function isAccessFailure(error: unknown, expectedForbiddenCode?: ExpectedBusinessForbidden): error is { status?: number; code?: string } {
  if (typeof error !== 'object' || error === null) return false
  const problem = error as { status?: number; code?: string }
  // A decision may be forbidden by separation of duties while the organization lease
  // remains valid. Only an explicitly opted-in, exact stable business code is exempt.
  if (problem.status === 403 && expectedForbiddenCode && problem.code === expectedForbiddenCode) return false
  return problem.status === 401 || problem.status === 403 || problem.code === 'ORGANIZATION_NOT_FOUND'
}

/** Use the combined signal even when the underlying provider does not honor cancellation. */
export async function runInOrganization<T>(
  scope: OrganizationScope,
  load: (signal: AbortSignal) => Promise<T>,
  signal?: AbortSignal,
  options?: { expectedForbiddenCode: ExpectedBusinessForbidden },
): Promise<T> {
  scope.assertCurrent()
  const combined = signal ? AbortSignal.any([signal, scope.signal]) : scope.signal
  combined.throwIfAborted()
  try {
    const result = await load(combined)
    scope.assertCurrent()
    combined.throwIfAborted()
    // New scoped APIs return Result failures for expected authorization denials.
    // Invalidate the UI lease without converting business failures into exceptions.
    if (result && typeof result === 'object' && 'ok' in result && result.ok === false && 'error' in result) {
      if (isAccessFailure(result.error, options?.expectedForbiddenCode)) scope.invalidateAccess(result.error)
    }
    return result
  } catch (error) {
    // A provider rejecting after revocation is stale too; callers must not surface
    // an old scope's errors/toasts in a different organization.
    scope.assertCurrent()
    combined.throwIfAborted()
    // Compatibility with pre-existing REST adapters that reject HTTP responses.
    if (isAccessFailure(error, options?.expectedForbiddenCode)) scope.invalidateAccess(error)
    throw error
  }
}

export function useOrganizationQuery<T>(key: QueryKey, load: (scope: OrganizationScope, signal: AbortSignal) => Promise<T>,
  options?: { refetchOnMount: 'always' }) {
  const scope = useOrganizationScope()
  const locale = useUiLocale()
  return useQuery({
    queryKey: organizationQueryKey(scope, key, locale),
    queryFn: ({ signal }) => runInOrganization(scope, combined => load(scope, combined), signal),
    retry: false,
    ...options,
  })
}
