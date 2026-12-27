import { useState } from 'react'
import type { OrganizationFailure, OrganizationResult } from '@/services/organizationsApi'
import { runInOrganization, useOrganizationScope, useScopedOperation } from '../organizationScope'

export type ActionNotice = OrganizationFailure | 'saved' | 'unconfirmed' | null
export type InvalidateAdminProjection = (refetchType: 'none' | 'active') => void

/** Each caller owns its business decisions; abort UI operations when the panel unmounts, even in the same organization. */
export function useAdminAction() {
  const scope = useOrganizationScope()
  const operation = useScopedOperation(scope)
  const [notice, setNotice] = useState<ActionNotice>(null)

  async function execute<T>(request: (signal: AbortSignal) => Promise<OrganizationResult<T>>,
    onSaved?: (value: T) => void, invalidate?: InvalidateAdminProjection, onDetachedSettlement?: () => void): Promise<void> {
    const signal = operation.start()
    if (!signal) return
    setNotice(null)
    let savedDelivered = false
    try {
      // A server write may commit after abort; reopening must start from a fresh projection.
      invalidate?.('none')
      const result = await runInOrganization(scope, request, signal)
      if (!operation.current(signal)) return
      if (!result.ok) { setNotice(result); return }
      setNotice('saved')
      savedDelivered = true
      onSaved?.(result.value)
    } catch {
      if (operation.current(signal)) setNotice('unconfirmed')
    } finally {
      const live = operation.finish(signal)
      // Metadata belongs to the lease, not to the lifetime of the editor that dispatched the write.
      if (scope.isCurrent()) {
        invalidate?.('active')
        // A detached role/member write could have changed the actor's current grants.
        if (!live && !savedDelivered) onDetachedSettlement?.()
      }
    }
  }

  return { execute, pending: operation.pending, notice, clearNotice: () => setNotice(null) }
}
