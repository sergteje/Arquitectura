import { useState, type FormEvent } from 'react'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { API_BASE } from '@/lib/constants'
import { problemMessage, type ProblemDetails } from '@/lib/problem'
import { t } from '@/lib/uiText'

import type { RecoveryMode } from '@/lib/accountRecoveryLink'

interface Props {
  mode: RecoveryMode
  onBack: () => void
}

export function AccountRecoveryPanel({ mode, onBack }: Props) {
  const [pending, setPending] = useState(false)
  const [error, setError] = useState('')
  const [done, setDone] = useState(false)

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
        setError(t('auth.recoveryEmailInvalid'))
        return
      }
    } else if (!/^[0-9a-f]{64}$/i.test(mode.token)) {
      setError(t('auth.recoveryInvalidLink'))
      return
    }
    if (mode.kind === 'reset' && (newPassword.length < 8 || newPassword !== fields.get('confirmPassword'))) {
      setError(t(newPassword.length < 8 ? 'auth.recoveryPasswordMinimum' : 'auth.passwordMismatch'))
      return
    }

    const endpoint = mode.kind === 'forgot' ? 'request-password-reset' : mode.kind === 'reset' ? 'reset-password' : 'verify-email'
    const body = mode.kind === 'forgot' ? { email }
      : mode.kind === 'reset' ? { token: mode.token, newPassword } : { token: mode.token }
    setPending(true)
    setError('')
    try {
      const response = await fetch(`${API_BASE}/api/auth/${endpoint}`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(body),
        referrerPolicy: 'no-referrer',
      })
      if (response.status === (mode.kind === 'forgot' ? 202 : 204)) {
        form.reset()
        setDone(true)
        return
      }
      const problem = await response.json().catch(() => null) as ProblemDetails | null
      setError(problemMessage(problem ?? { status: response.status }, t('auth.recoveryFailed')))
    } catch {
      setError(t('auth.recoveryFailed'))
    } finally {
      setPending(false)
    }
  }

  return (
    <div className="space-y-4">
      {!done ? (
        <form className="space-y-4" onSubmit={submit} noValidate>
          <p className="text-sm text-muted-foreground">{t(mode.kind === 'forgot' ? 'auth.recoveryDescription'
            : mode.kind === 'reset' ? 'auth.resetDescription' : 'auth.verificationDescription')}</p>
          {mode.kind === 'forgot' && (
            <div className="space-y-2">
              <Label htmlFor="recovery-email">{t('app.email')}</Label>
              <Input id="recovery-email" name="email" type="email" autoComplete="email" required maxLength={255} />
            </div>
          )}
          {mode.kind === 'reset' && (
            <fieldset disabled={pending} className="space-y-4">
              <div className="space-y-2">
                <Label htmlFor="recovery-password">{t('auth.newPassword')}</Label>
                <Input id="recovery-password" name="newPassword" type="password" autoComplete="new-password" minLength={8} required />
              </div>
              <div className="space-y-2">
                <Label htmlFor="recovery-confirm">{t('auth.confirmPassword')}</Label>
                <Input id="recovery-confirm" name="confirmPassword" type="password" autoComplete="new-password" minLength={8} required />
              </div>
            </fieldset>
          )}
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <Button type="submit" className="w-full" disabled={pending}>{t(mode.kind === 'forgot'
            ? 'auth.sendResetLink' : mode.kind === 'reset' ? 'auth.resetPassword' : 'auth.verifyEmail')}</Button>
        </form>
      ) : (
        <p role="status">{t(mode.kind === 'forgot' ? 'auth.recoveryAccepted'
          : mode.kind === 'reset' ? 'auth.passwordResetDone' : 'auth.emailVerified')}</p>
      )}
      <Button type="button" className="w-full" variant="outline" disabled={pending} onClick={onBack}>{t('auth.backToLogin')}</Button>
    </div>
  )
}
