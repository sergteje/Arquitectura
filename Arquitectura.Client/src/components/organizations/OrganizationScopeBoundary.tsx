import { useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { isCurrentSession } from '@/stores/authStore'
import { OrganizationScopeContext, type OrganizationScope } from './organizationScope'
import type { OrganizationContext } from '@/services/organizationsApi'

interface Props {
  context: OrganizationContext
  userId: number
  epoch: number
  revision: number
  selectionSignal: AbortSignal
  onAccessDenied: (error?: { status?: number; code?: string }) => void
  children: ReactNode
}

function ScopeLease({ context, userId, epoch, revision, selectionSignal, onAccessDenied, children }: Props) {
  const [client] = useState(() => new QueryClient({ defaultOptions: { queries: { retry: false } } }))
  // The selection signal is aborted synchronously before switching; unmount also aborts
  // a permission revision, membership removal, or failed revalidation.
  const [lease] = useState(() => new AbortController())
  const lifecycle = useRef({ active: true, version: 0 })
  const [scope] = useState<OrganizationScope>(() => {
    const signal = AbortSignal.any([lease.signal, selectionSignal])
    const isCurrent = () => lifecycle.current.active && isCurrentSession(epoch) && !signal.aborted
    return {
      ...context, userId, sessionEpoch: epoch, revision, signal, isCurrent, invalidateAccess: onAccessDenied,
      assertCurrent: () => {
        if (!isCurrent()) throw new DOMException('Organization scope changed', 'AbortError')
      },
    }
  })

  useLayoutEffect(() => {
    const state = lifecycle.current
    const version = ++state.version
    state.active = true
    const clear = () => { void client.cancelQueries(); client.clear() }
    selectionSignal.addEventListener('abort', clear)
    return () => {
      state.active = false
      selectionSignal.removeEventListener('abort', clear)
      // StrictMode immediately replays effects; the old lease is not revoked in
      // that simulation. A true unmount rejects callbacks synchronously.
      queueMicrotask(() => {
        if (state.version === version && !state.active) {
          lease.abort()
          clear()
        }
      })
    }
  }, [client, lease, selectionSignal])

  return <OrganizationScopeContext.Provider value={scope}>
    <QueryClientProvider client={client}>{children}</QueryClientProvider>
  </OrganizationScopeContext.Provider>
}

/** Remount the entire scoped subtree on selection or effective permission change. */
export function OrganizationScopeBoundary(props: Props) {
  const key = JSON.stringify([props.epoch, props.userId, props.context.organizationId, props.revision, props.context.permissions])
  return <ScopeLease key={key} {...props} />
}
