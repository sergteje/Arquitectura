import { useEffect, useLayoutEffect, useRef, useState } from 'react'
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
  // A dialog's native listener may invoke a callback from an earlier render.
  // Read the latest committed form status, and never expose an uncommitted render.
  const current = useRef({ dirty, saving, isActive })
  useLayoutEffect(() => { current.current = { dirty, saving, isActive } }, [dirty, saving, isActive])
  const [pendingAction, setPendingAction] = useState<(() => void) | null>(null)
  const blocker = useBlocker(() => {
    const status = current.current
    return (status.dirty || status.saving) && status.isActive()
  })

  useBeforeUnload((event) => {
    const status = current.current
    if ((status.dirty || status.saving) && status.isActive()) {
      event.preventDefault()
      event.returnValue = true
    }
  })

  // Do not discard/close a write already in flight; cancel its attempted SPA navigation.
  useEffect(() => {
    if (saving && blocker.state === 'blocked') blocker.reset()
  }, [blocker, saving])

  function requestLeave(action: () => void) {
    const status = current.current
    if (status.saving) return
    if (status.dirty && status.isActive()) setPendingAction(() => action)
    else action()
  }

  function cancelLeave() {
    setPendingAction(null)
    if (blocker.state === 'blocked') blocker.reset()
  }

  function confirmLeave() {
    const status = current.current
    if (status.saving || !status.isActive()) {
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
