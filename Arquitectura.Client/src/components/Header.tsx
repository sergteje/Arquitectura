import { LanguageSelect } from '@/components/LanguageSelect'
import { t, useUiLocale } from '@/lib/uiText'
import { useId, useRef, useState } from 'react'
import { Cloud, KeyRound, LogOut, MailCheck, Menu, ShieldCheck, X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { ThemeToggle } from './ThemeToggle'
import { ChangePasswordDialog } from './auth/ChangePasswordDialog'
import { OwnSessionsDialog } from './auth/OwnSessionsDialog'
import { APP_NAME, API_BASE } from '@/lib/constants'
import { getValidAccessToken, isCurrentSession, useAuthStore } from '@/stores/authStore'
import { toast } from 'sonner'
import { problemMessage, type ProblemDetails } from '@/lib/problem'

interface HeaderProps {
  user?: { firstName: string; lastName: string; emailConfirmed?: boolean } | null
  onLogout: () => void
}

export function Header({ user, onLogout }: HeaderProps) {
  useUiLocale()
  const [menuOpen, setMenuOpen] = useState(false)
  const [passwordOpen, setPasswordOpen] = useState(false)
  const [sessionsOpen, setSessionsOpen] = useState(false)
  const sessionEpoch = useAuthStore(state => state.sessionEpoch)
  const [verificationPending, setVerificationPending] = useState(false)
  const menuId = useId()
  const menuTrigger = useRef<HTMLButtonElement>(null)
  function closeMenu() { setMenuOpen(false); menuTrigger.current?.focus() }

  async function requestVerification() {
    if (verificationPending) return
    setVerificationPending(true)
    const epoch = useAuthStore.getState().sessionEpoch
    try {
      const token = await getValidAccessToken(epoch)
      if (!token || !isCurrentSession(epoch)) return
      const response = await fetch(`${API_BASE}/api/auth/request-email-verification`, {
        method: 'POST', headers: { Authorization: `Bearer ${token}` },
      })
      if (isCurrentSession(epoch)) {
        if (response.status === 202) toast.success(t('auth.verificationAccepted'))
        else {
          const problem = await response.json().catch(() => null) as ProblemDetails | null
          if (isCurrentSession(epoch)) toast.error(problemMessage(problem ?? { status: response.status }, t('auth.recoveryFailed')))
        }
      }
    } catch {
      if (isCurrentSession(epoch)) toast.error(t('auth.recoveryFailed'))
    } finally {
      setVerificationPending(false)
    }
  }

  return (
    <>
      <header className="sticky top-0 z-50 border-b bg-card text-card-foreground"
        onKeyDown={event => { if (menuOpen && event.key === 'Escape') { event.preventDefault(); closeMenu() } }}>
        <div className="mx-auto flex min-h-14 w-full max-w-screen-2xl items-center justify-between gap-2 px-3 py-2 sm:px-6">
          <div className="flex min-w-0 items-center gap-2 sm:gap-3">
            <div className="flex size-8 shrink-0 items-center justify-center rounded-md bg-primary text-primary-foreground">
              <Cloud className="size-4" aria-hidden="true"/>
            </div>
            <div className="min-w-0">
              <p className="truncate text-sm font-semibold tracking-tight sm:text-base">{APP_NAME}</p>
              <p className="hidden text-xs text-muted-foreground lg:block">{t('app.tagline')}</p>
            </div>
          </div>

          <div className="hidden min-w-0 items-center gap-2 md:flex">
            {user && <span className="max-w-40 truncate text-sm font-medium" title={user.firstName + ' ' + user.lastName}>
              {user.firstName} {user.lastName}
            </span>}
            <div className="flex shrink-0 items-center gap-1 border-r pr-2">
              {user && !user.emailConfirmed && (
                <Button variant="ghost" size="icon" title={t('auth.requestVerification')} aria-label={t('auth.requestVerification')}
                  disabled={verificationPending} onClick={() => void requestVerification()}>
                  <MailCheck className="size-4" aria-hidden="true"/>
                </Button>
              )}
              {user && (
                <Button variant="ghost" size="icon" title={t('sessions.title')} aria-label={t('sessions.title')}
                  onClick={() => setSessionsOpen(true)}>
                  <ShieldCheck className="size-4" aria-hidden="true"/>
                </Button>
              )}
              {user && (
                <Button variant="ghost" size="icon" title={t('auth.changePassword')} aria-label={t('auth.changePassword')}
                  onClick={() => setPasswordOpen(true)}>
                  <KeyRound className="size-4" aria-hidden="true"/>
                </Button>
              )}
              <Button variant="ghost" size="icon" onClick={onLogout} title={t('app.logout')} aria-label={t('app.logout')}>
                <LogOut className="size-4" aria-hidden="true"/>
              </Button>
            </div>
            <LanguageSelect/>
            <ThemeToggle/>
          </div>

          <div className="flex shrink-0 items-center gap-1 md:hidden">
            <LanguageSelect/>
            <ThemeToggle/>
            <Button ref={menuTrigger} variant="ghost" size="icon"
              aria-expanded={menuOpen} aria-controls={menuId} aria-label={t('app.accountMenu')} title={t('app.accountMenu')}
              onClick={() => setMenuOpen(!menuOpen)}>
              {menuOpen ? <X className="size-5" aria-hidden="true"/> : <Menu className="size-5" aria-hidden="true"/>}
            </Button>
          </div>
        </div>

        <div id={menuId} hidden={!menuOpen} className="border-t bg-card md:hidden">
          <div className="mx-auto max-w-screen-2xl space-y-1 px-3 py-3 sm:px-6">
            {user && <p className="break-words px-3 py-2 text-sm font-semibold">{user.firstName} {user.lastName}</p>}
            {user && !user.emailConfirmed && (
              <Button variant="ghost" className="w-full min-h-11 justify-start" disabled={verificationPending} onClick={() => {
                closeMenu(); void requestVerification()
              }}>
                <MailCheck className="mr-2 size-4" aria-hidden="true"/>{t('auth.requestVerification')}
              </Button>
            )}
            {user && (
              <Button variant="ghost" className="w-full min-h-11 justify-start" onClick={() => {
                closeMenu(); setSessionsOpen(true)
              }}>
                <ShieldCheck className="mr-2 size-4" aria-hidden="true"/>{t('sessions.title')}
              </Button>
            )}
            {user && (
              <Button variant="ghost" className="w-full min-h-11 justify-start" onClick={() => {
                closeMenu(); setPasswordOpen(true)
              }}>
                <KeyRound className="mr-2 size-4" aria-hidden="true"/>{t('auth.changePassword')}
              </Button>
            )}
            <Button variant="ghost" className="w-full min-h-11 justify-start" onClick={() => {
              onLogout(); closeMenu()
            }}>
              <LogOut className="mr-2 size-4" aria-hidden="true"/>{t('app.logout')}
            </Button>
          </div>
        </div>
      </header>
      {user && <ChangePasswordDialog open={passwordOpen} onOpenChange={setPasswordOpen} />}
      {user && sessionsOpen && <OwnSessionsDialog key={sessionEpoch} onClose={() => setSessionsOpen(false)} />}
    </>
  )
}