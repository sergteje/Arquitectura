import { InlineFeedback } from '@/shared/ui/operationalFeedback'
import { useEffect, useRef, useState } from 'react'
import { toast } from 'sonner'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { AlertDialog, AlertDialogAction, AlertDialogCancel, AlertDialogContent, AlertDialogDescription, AlertDialogFooter,
  AlertDialogHeader, AlertDialogTitle } from '@/components/ui/alert-dialog'
import { API_BASE } from '@/lib/constants'
import { problemMessage, type ProblemDetails } from '@/lib/problem'
import { t, useUiLocale, type UiLocale, type UiTextKey } from '@/lib/uiText'
import { getValidAccessToken, isCurrentSession, useAuthStore } from '@/stores/authStore'

interface OwnSession {
  id: string
  expiresAt: string
  isCurrent: boolean
}

type Revocation = { kind: 'individual'; session: OwnSession } | { kind: 'others' | 'all' }

interface Props {
  onClose: () => void
}

function formatExpiry(value: string, locale: UiLocale) {
  const expiry = new Date(value)
  return Number.isNaN(expiry.getTime()) ? t('sessions.unknownExpiry')
    : new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeStyle: 'short' }).format(expiry)
}

export function OwnSessionsDialog({ onClose }: Props) {
  const locale = useUiLocale()
  const [sessions, setSessions] = useState<OwnSession[]>([])
  const [loading, setLoading] = useState(true)
  const [pending, setPending] = useState(false)
  const [error, setError] = useState<{ key: UiTextKey; problem?: ProblemDetails } | null>(null)
  const [confirmation, setConfirmation] = useState<Revocation | null>(null)
  const busy = useRef(false)
  const epoch = useAuthStore.getState().sessionEpoch

  useEffect(() => {
    const controller = new AbortController()

    async function initialLoad() {
      try {
        const token = await getValidAccessToken(epoch)
        if (!token || !isCurrentSession(epoch) || controller.signal.aborted) return
        const response = await fetch(`${API_BASE}/api/auth/sessions`, {
          headers: { Authorization: `Bearer ${token}` },
          signal: controller.signal,
        })
        if (!isCurrentSession(epoch) || controller.signal.aborted) return
        if (response.status === 401) {
          useAuthStore.getState().logout()
          return
        }
        if (!response.ok) {
          const problem = await response.json().catch(() => null) as ProblemDetails | null
          if (!controller.signal.aborted && isCurrentSession(epoch)) {
            setError({ key: 'sessions.loadFailed', problem: problem ?? { status: response.status } })
          }
          return
        }
        const data = await response.json() as OwnSession[]
        if (!controller.signal.aborted && isCurrentSession(epoch)) setSessions(data)
      } catch {
        if (!controller.signal.aborted && isCurrentSession(epoch)) setError({ key: 'sessions.loadFailed' })
      } finally {
        if (!controller.signal.aborted && isCurrentSession(epoch)) setLoading(false)
      }
    }

    void initialLoad()
    return () => controller.abort()
  }, [epoch])

  async function revoke() {
    if (!confirmation || busy.current) return
    const action = confirmation
    const logsOut = action.kind === 'all' || (action.kind === 'individual' && action.session.isCurrent)
    const endpoint = action.kind === 'individual'
      ? 'sessions/revoke'
      : action.kind === 'others' ? 'sessions/revoke-others' : 'sessions/revoke-all'
    busy.current = true
    setPending(true)
    setError(null)

    try {
      const token = await getValidAccessToken(epoch)
      if (!token || !isCurrentSession(epoch)) return
      const response = await fetch(`${API_BASE}/api/auth/${endpoint}`, {
        method: 'POST',
        headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
        body: action.kind === 'individual' ? JSON.stringify({ sessionId: action.session.id }) : undefined,
      })
      if (!isCurrentSession(epoch)) return
      if (response.status === 401) {
        useAuthStore.getState().logout()
        return
      }
      if (response.status === 204 && logsOut) {
        useAuthStore.getState().logout()
        toast.success(t('sessions.revokedCurrent'))
        return
      }
      if (response.status !== 204) {
        const problem = await response.json().catch(() => null) as ProblemDetails | null
        if (!isCurrentSession(epoch)) return
        setError({ key: 'sessions.revokeFailed', problem: problem ?? { status: response.status } })
        if (response.status !== 404) return
      } else {
        toast.success(t('sessions.revoked'))
      }

      // Reload the authoritative list rather than guessing which refresh
      // credentials survived a concurrent rotation, login or revocation.
      const refreshed = await fetch(`${API_BASE}/api/auth/sessions`, {
        headers: { Authorization: `Bearer ${token}` },
      })
      if (!isCurrentSession(epoch)) return
      if (refreshed.status === 401) {
        useAuthStore.getState().logout()
        return
      }
      if (!refreshed.ok) { setError({ key: 'sessions.loadFailed' }); return }
      const data = await refreshed.json() as OwnSession[]
      if (isCurrentSession(epoch)) setSessions(data)
    } catch {
      if (isCurrentSession(epoch)) setError({ key: 'sessions.revokeUnconfirmed' })
    } finally {
      busy.current = false
      setPending(false)
      setConfirmation(null)
    }
  }

  return (
    <Dialog open onOpenChange={open => { if (!open && !busy.current) onClose() }}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{t('sessions.title')}</DialogTitle>
          <DialogDescription>{t('sessions.description')}</DialogDescription>
        </DialogHeader>
        {loading && <p role="status" className="text-sm text-muted-foreground">{t('sessions.loading')}</p>}
        {error && <InlineFeedback tone="destructive" role="alert" className="py-3">{error.problem ? problemMessage(error.problem, t(error.key)) : t(error.key)}</InlineFeedback>}
        {!loading && sessions.length > 0 && (
          <ul aria-label={t('sessions.title')} className="max-h-80 space-y-2 overflow-y-auto p-0.5">
            {sessions.map(session => (
              <li key={session.id} className="flex flex-col gap-3 rounded-lg border p-3 sm:flex-row sm:items-center sm:justify-between">
                <div className="min-w-0">
                  <p className="break-words font-medium">{session.isCurrent ? t('sessions.current') : t('sessions.device', { id: session.id.slice(-8) })}</p>
                  <p className="text-sm text-muted-foreground">{t('sessions.expires', {
                    date: formatExpiry(session.expiresAt, locale),
                  })}</p>
                </div>
                <Button variant="outline" size="sm" disabled={pending} className="shrink-0 max-sm:min-h-11"
                  aria-label={t('sessions.revokeSession', { id: session.isCurrent ? t('sessions.current') : t('sessions.device', { id: session.id.slice(-8) }) })}
                  onClick={() => setConfirmation({ kind: 'individual', session })}>{t('sessions.revoke')}</Button>
              </li>
            ))}
          </ul>
        )}
        <DialogFooter className="border-t pt-4">
          <Button type="button" variant="outline" disabled={pending || loading || !sessions.some(s => !s.isCurrent)}
            onClick={() => setConfirmation({ kind: 'others' })}>{t('sessions.revokeOthers')}</Button>
          <Button type="button" variant="destructive" disabled={pending || loading || sessions.length === 0}
            onClick={() => setConfirmation({ kind: 'all' })}>{t('sessions.revokeAll')}</Button>
        </DialogFooter>
        <AlertDialog open={confirmation !== null} onOpenChange={open => { if (!open && !busy.current) setConfirmation(null) }}>
          <AlertDialogContent>
            <AlertDialogHeader>
              <AlertDialogTitle>{t('sessions.confirmTitle')}</AlertDialogTitle>
              <AlertDialogDescription>{t(confirmation?.kind === 'all' ||
                (confirmation?.kind === 'individual' && confirmation.session.isCurrent)
                ? 'sessions.confirmCurrent' : 'sessions.confirmOther')}</AlertDialogDescription>
            </AlertDialogHeader>
            <AlertDialogFooter>
              <AlertDialogCancel disabled={pending}>{t('common.cancel')}</AlertDialogCancel>
              <AlertDialogAction disabled={pending} aria-busy={pending}
                className="bg-destructive-action text-destructive-foreground hover:bg-destructive-hover" onClick={event => {
                event.preventDefault()
                void revoke()
              }}>{t('sessions.confirm')}</AlertDialogAction>
            </AlertDialogFooter>
          </AlertDialogContent>
        </AlertDialog>
      </DialogContent>
    </Dialog>
  )
}
