import { useState } from 'react'
import type { OrganizationFailure, OrganizationResult } from '@/services/organizationsApi'
import { runInOrganization, useOrganizationScope, useScopedOperation } from '../organizationScope'

export type ActionNotice = OrganizationFailure | 'saved' | 'unconfirmed' | null

/** Each caller owns its business decisions; abort UI operations when the panel unmounts, even in the same organization. */
export function useAdminAction() {
  const scope = useOrganizationScope()
  const operation = useScopedOperation(scope)
  const [notice, setNotice] = useState<ActionNotice>(null)

  async function execute<T>(request: (signal: AbortSignal) => Promise<OrganizationResult<T>>,
    onSaved?: (value: T) => void, onSettled?: () => void): Promise<void> {
    const signal = operation.start()
    if (!signal) return
    setNotice(null)
    try {
      const result = await runInOrganization(scope, request, signal)
      if (!operation.current(signal)) return
      if (!result.ok) { setNotice(result); return }
      setNotice('saved')
      onSaved?.(result.value)
    } catch {
      if (operation.current(signal)) setNotice('unconfirmed')
    } finally {
      if (operation.finish(signal)) onSettled?.()
    }
  }

  return { execute, pending: operation.pending, notice, clearNotice: () => setNotice(null) }
}
