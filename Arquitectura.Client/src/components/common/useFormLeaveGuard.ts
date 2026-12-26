import { useEffect, useState } from 'react'
import { useBeforeUnload, useBlocker } from 'react-router-dom'

export interface FormStatus {
  dirty: boolean
  saving: boolean
}

/** Use once for the active editor inside a data router. Forced security exits may bypass the guard. */
export function useFormLeaveGuard(
  { dirty, saving }: FormStatus,
  isActive: () => boolean = () => true,
) {
  const [pendingAction, setPendingAction] = useState<(() => void) | null>(null)
  const blocker = useBlocker(() => (dirty || saving) && isActive())

  useBeforeUnload((event) => {
    if ((dirty || saving) && isActive()) {
      event.preventDefault()
      event.returnValue = true
    }
  })

  // Do not discard/close a write already in flight; cancel its attempted SPA navigation.
  useEffect(() => {
    if (saving && blocker.state === 'blocked') blocker.reset()
  }, [blocker, saving])

  function requestLeave(action: () => void) {
    if (saving) return
    if (dirty && isActive()) setPendingAction(() => action)
    else action()
  }

  function cancelLeave() {
    setPendingAction(null)
    if (blocker.state === 'blocked') blocker.reset()
  }

  function confirmLeave() {
    if (saving || !isActive()) {
      cancelLeave()
      return
    }
    setPendingAction(null)
    if (blocker.state === 'blocked') blocker.proceed()
    else pendingAction?.()
  }

  return {
    requestLeave,
    cancelLeave,
    confirmLeave,
    confirmationOpen: !saving && (pendingAction !== null || blocker.state === 'blocked'),
  }
}
