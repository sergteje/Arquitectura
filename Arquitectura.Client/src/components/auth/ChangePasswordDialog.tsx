import { InlineFeedback } from '@/shared/ui/operationalFeedback'
import { useRef, useState, type FormEvent } from 'react'
import { toast } from 'sonner'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { TextField } from '@/components/ui/fields'
import { PendingButton } from '@/components/ui/pending-button'
import { API_BASE } from '@/lib/constants'
import { problemMessage, type ProblemDetails } from '@/lib/problem'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'
import { getValidAccessToken, isCurrentSession, useAuthStore } from '@/stores/authStore'

interface Props {
  open: boolean
  onOpenChange: (open: boolean) => void
}

export function ChangePasswordDialog({ open, onOpenChange }: Props) {
  useUiLocale()
  const [pending, setPending] = useState(false)
  const [error, setError] = useState<{ key: UiTextKey; problem?: ProblemDetails } | null>(null)
  const formRef = useRef<HTMLFormElement>(null)
  const submitting = useRef(false)

  function setOpen(next: boolean) {
    if (submitting.current) return
    if (!next) {
      formRef.current?.reset()
      setError(null)
    }
    onOpenChange(next)
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (submitting.current) return
    const form = event.currentTarget
    const data = new FormData(form)
    const currentPassword = String(data.get('currentPassword') ?? '')
    const newPassword = String(data.get('newPassword') ?? '')
    if (newPassword !== data.get('confirmPassword')) {
      setError({ key: 'auth.passwordMismatch' })
      return
    }
    if (currentPassword === newPassword) {
      setError({ key: 'auth.passwordUnchanged' })
      return
    }
    if (!currentPassword || newPassword.length < 8) {
      setError({ key: 'auth.passwordMinimum' })
      return
    }

    submitting.current = true
    setPending(true)
    setError(null)
    const epoch = useAuthStore.getState().sessionEpoch
    try {
      const token = await getValidAccessToken(epoch)
      if (!isCurrentSession(epoch)) return
      if (!token) {
        useAuthStore.getState().logout()
        return
      }
      const response = await fetch(`${API_BASE}/api/auth/change-password`, {
        method: 'POST',
        headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
        body: JSON.stringify({ currentPassword, newPassword }),
      })
      if (!isCurrentSession(epoch)) return
      form.reset()
      if (response.status === 204) {
        onOpenChange(false)
        useAuthStore.getState().logout()
        toast.success(t('auth.passwordChanged'))
        return
      }

      if (response.status === 401) {
        useAuthStore.getState().logout()
        toast.error(t('auth.sessionStale'))
        return
      }
      const problem = await response.json().catch(() => null) as ProblemDetails | null
      if (isCurrentSession(epoch)) {
        setError({ key: 'auth.passwordChangeFailed', problem: problem ?? { status: response.status } })
      }
    } catch {
      if (isCurrentSession(epoch)) {
        form.reset()
        setError({ key: 'auth.passwordChangeUnconfirmed' })
      }
    } finally {
      submitting.current = false
      setPending(false)
    }
  }

  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{t('auth.changePassword')}</DialogTitle>
          <DialogDescription>{t('auth.passwordDescription')}</DialogDescription>
        </DialogHeader>
        <form ref={formRef} onSubmit={submit} className="min-w-0 space-y-4" noValidate>
          <fieldset disabled={pending} className="min-w-0 space-y-4">
            <TextField id="current-password" label={t('auth.currentPassword')} name="currentPassword" type="password" autoComplete="current-password" required className="max-sm:min-h-11" />
            <TextField id="new-password" label={t('auth.newPassword')} name="newPassword" type="password" autoComplete="new-password" required minLength={8} className="max-sm:min-h-11" />
            <TextField id="confirm-password" label={t('auth.confirmPassword')} name="confirmPassword" type="password" autoComplete="new-password" required minLength={8} className="max-sm:min-h-11" />
          </fieldset>
          {error && <InlineFeedback tone="destructive" role="alert" className="py-3">{error.problem ? problemMessage(error.problem, t(error.key)) : t(error.key)}</InlineFeedback>}
          <DialogFooter className="border-t pt-4">
            <Button type="button" variant="outline" disabled={pending} onClick={() => setOpen(false)}>{t('common.cancel')}</Button>
            <PendingButton type="submit" pending={pending} pendingLabel={t('auth.saving')}>{t('auth.changePassword')}</PendingButton>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
