import { InlineFeedback } from '@/shared/ui/operationalFeedback'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Button } from '@/components/ui/button'
import { TextField } from '@/components/ui/fields'
import { PendingButton } from '@/components/ui/pending-button'
import { API_BASE } from '@/lib/constants'
import { problemMessage, type ProblemDetails } from '@/lib/problem'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'

import type { RecoveryMode } from '@/lib/accountRecoveryLink'

interface Props {
  mode: RecoveryMode
  onBack: () => void
}

export function AccountRecoveryPanel({ mode, onBack }: Props) {
  useUiLocale()
  const [pending, setPending] = useState(false)
  const [error, setError] = useState<{ key: UiTextKey; problem?: ProblemDetails } | null>(null)
  const [done, setDone] = useState(false)
  const activeRequest = useRef<AbortController | null>(null)
  useEffect(() => () => activeRequest.current?.abort(), [])

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (pending) return
    const form = event.currentTarget
    const fields = new FormData(form)
    const email = String(fields.get('email') ?? '')
    const newPassword = String(fields.get('newPassword') ?? '')
    if (mode.kind === 'forgot') {
      const field = form.elements.namedItem('email') as HTMLInputElement
      if (!email || email.length > 255 || field.validity.typeMismatch) {
        setError({ key: 'auth.recoveryEmailInvalid' })
        return
      }
    } else if (!/^[0-9a-f]{64}$/i.test(mode.token)) {
      setError({ key: 'auth.recoveryInvalidLink' })
      return
    }
    if (mode.kind === 'reset' && (newPassword.length < 8 || newPassword !== fields.get('confirmPassword'))) {
      setError({ key: newPassword.length < 8 ? 'auth.recoveryPasswordMinimum' : 'auth.passwordMismatch' })
      return
    }

    const endpoint = mode.kind === 'forgot' ? 'request-password-reset' : mode.kind === 'reset' ? 'reset-password' : 'verify-email'
    const body = mode.kind === 'forgot' ? { email }
      : mode.kind === 'reset' ? { token: mode.token, newPassword } : { token: mode.token }
    const controller = new AbortController()
    activeRequest.current = controller
    setPending(true)
    setError(null)
    try {
      const response = await fetch(`${API_BASE}/api/auth/${endpoint}`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(body),
        referrerPolicy: 'no-referrer',
        signal: controller.signal,
      })
      if (controller.signal.aborted) return
      if (response.status === (mode.kind === 'forgot' ? 202 : 204)) {
        form.reset()
        setDone(true)
        return
      }
      const problem = await response.json().catch(() => null) as ProblemDetails | null
      if (controller.signal.aborted) return
      setError({ key: 'auth.recoveryFailed', problem: problem ?? { status: response.status } })
    } catch {
      if (!controller.signal.aborted) setError({ key: 'auth.recoveryFailed' })
    } finally {
      if (activeRequest.current === controller) activeRequest.current = null
      if (!controller.signal.aborted) setPending(false)
    }
  }

  return (
    <div className="min-w-0 space-y-4">
      {!done ? (
        <form className="min-w-0 space-y-4" onSubmit={submit} noValidate>
          <p className="text-sm text-muted-foreground">{t(mode.kind === 'forgot' ? 'auth.recoveryDescription'
            : mode.kind === 'reset' ? 'auth.resetDescription' : 'auth.verificationDescription')}</p>
          {mode.kind === 'forgot' && (
            <TextField id="recovery-email" label={t('app.email')} name="email" type="email" autoComplete="email" required maxLength={255} className="max-sm:min-h-11" />
          )}
          {mode.kind === 'reset' && (
            <fieldset disabled={pending} className="min-w-0 space-y-4">
              <TextField id="recovery-password" label={t('auth.newPassword')} name="newPassword" type="password" autoComplete="new-password" minLength={8} required className="max-sm:min-h-11" />
              <TextField id="recovery-confirm" label={t('auth.confirmPassword')} name="confirmPassword" type="password" autoComplete="new-password" minLength={8} required className="max-sm:min-h-11" />
            </fieldset>
          )}
          {error && <InlineFeedback tone="destructive" role="alert" className="py-3">{error.problem ? problemMessage(error.problem, t(error.key)) : t(error.key)}</InlineFeedback>}
          <PendingButton type="submit" className="h-auto min-h-9 w-full whitespace-normal max-sm:min-h-11" pending={pending}>{t(mode.kind === 'forgot'
            ? 'auth.sendResetLink' : mode.kind === 'reset' ? 'auth.resetPassword' : 'auth.verifyEmail')}</PendingButton>
        </form>
      ) : (
        <InlineFeedback tone="success" role="status" className="py-3">{t(mode.kind === 'forgot' ? 'auth.recoveryAccepted'
          : mode.kind === 'reset' ? 'auth.passwordResetDone' : 'auth.emailVerified')}</InlineFeedback>
      )}
      <Button type="button" className="h-auto min-h-9 w-full whitespace-normal max-sm:min-h-11" variant="outline" disabled={pending} onClick={onBack}>{t('auth.backToLogin')}</Button>
    </div>
  )
}
