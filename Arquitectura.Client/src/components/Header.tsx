import { LanguageSelect } from '@/components/LanguageSelect'
import { t, useUiLocale } from '@/lib/uiText'
import { useState } from 'react'
import { Cloud, KeyRound, LogOut, MailCheck, Menu, ShieldCheck, X } from 'lucide-react'
import { useTheme } from '@/lib/theme'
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
  const { resolvedTheme } = useTheme()
  const [menuOpen, setMenuOpen] = useState(false)
  const [passwordOpen, setPasswordOpen] = useState(false)
  const [sessionsOpen, setSessionsOpen] = useState(false)
  const sessionEpoch = useAuthStore(state => state.sessionEpoch)
  const isDark = resolvedTheme === 'dark'
  const [verificationPending, setVerificationPending] = useState(false)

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
      <header className="sticky top-0 z-50 w-full backdrop-blur-xl border-b border-white/10">
        <div className="container flex h-16 items-center justify-between mx-auto px-4 max-w-6xl">
          {/* Logo */}
          <div className="flex items-center gap-3">
            <div className="flex h-10 w-10 items-center justify-center rounded-xl bg-blue-600 text-white shadow-lg shadow-blue-500/30">
              <Cloud className="h-5 w-5" />
            </div>
            <div>
              <h1 className={`text-xl font-bold tracking-tight ${isDark ? 'text-white' : 'text-slate-950'}`}>
                {APP_NAME}
              </h1>
              <p className={`text-xs ${isDark ? 'text-slate-400' : 'text-slate-700'}`}>
                {t('app.tagline')}
              </p>
            </div>
          </div>

          {/* Desktop Navigation */}
          <div className={`hidden md:flex items-center gap-3 ${isDark ? 'text-slate-200' : 'text-slate-700'}`}>
            {user && (
              <span className="text-sm font-medium">
                {user.firstName} {user.lastName}
              </span>
            )}
            {user && !user.emailConfirmed && (
              <Button variant="ghost" size="icon" title={t('auth.requestVerification')} aria-label={t('auth.requestVerification')}
                disabled={verificationPending} onClick={() => void requestVerification()}>
                <MailCheck className="h-4 w-4" />
              </Button>
            )}
            {user && (
              <Button variant="ghost" size="icon" title={t('sessions.title')} aria-label={t('sessions.title')}
                onClick={() => setSessionsOpen(true)}>
                <ShieldCheck className="h-4 w-4" />
              </Button>
            )}
            {user && (
              <Button variant="ghost" size="icon" title={t('auth.changePassword')} aria-label={t('auth.changePassword')}
                onClick={() => setPasswordOpen(true)}>
                <KeyRound className="h-4 w-4" />
              </Button>
            )}
            <Button 
              variant="ghost" 
              size="icon"
              onClick={onLogout}
              title={t('app.logout')}
              className={`h-9 w-9 ${isDark ? 'hover:bg-white/10' : 'hover:bg-slate-300'}`}
            >
              <LogOut className="h-4 w-4" />
            </Button>
            <LanguageSelect />
            <ThemeToggle />
          </div>

          {/* Mobile Menu Button */}
          <div className="md:hidden flex items-center gap-2">
            <LanguageSelect />
            <ThemeToggle />
            <Button
              variant="ghost"
              size="icon"
              onClick={() => setMenuOpen(!menuOpen)}
              className={isDark ? 'text-white' : 'text-slate-900'}
            >
              {menuOpen ? <X className="h-5 w-5" /> : <Menu className="h-5 w-5" />}
            </Button>
          </div>
        </div>

        {/* Mobile Menu */}
        {menuOpen && (
          <div className={`md:hidden border-t ${isDark ? 'border-white/10 bg-black/20' : 'border-slate-300/50 bg-white/50'}`}>
            <div className="container px-4 py-4 space-y-3">
              {user && (
                <div className={`text-sm px-3 py-2 ${isDark ? 'text-slate-300' : 'text-slate-700'}`}>
                  {user.firstName} {user.lastName}
                </div>
              )}
              {user && !user.emailConfirmed && (
                <Button variant="ghost" className="w-full justify-start" disabled={verificationPending} onClick={() => {
                  setMenuOpen(false)
                  void requestVerification()
                }}>
                  <MailCheck className="h-4 w-4 mr-2" />{t('auth.requestVerification')}
                </Button>
              )}
              {user && (
                <Button variant="ghost" className="w-full justify-start" onClick={() => {
                  setMenuOpen(false)
                  setSessionsOpen(true)
                }}>
                  <ShieldCheck className="h-4 w-4 mr-2" />{t('sessions.title')}
                </Button>
              )}
              {user && (
                <Button variant="ghost" className="w-full justify-start" onClick={() => {
                  setMenuOpen(false)
                  setPasswordOpen(true)
                }}>
                  <KeyRound className="h-4 w-4 mr-2" />{t('auth.changePassword')}
                </Button>
              )}
              <Button 
                variant="ghost"
                className={`w-full justify-start ${
                  isDark ? 'hover:bg-white/10' : 'hover:bg-slate-200'
                }`}
                onClick={() => {
                  onLogout()
                  setMenuOpen(false)
                }}
              >
                <LogOut className="h-4 w-4 mr-2" />{t('app.logout')}
              </Button>
            </div>
          </div>
        )}
      </header>
      {user && <ChangePasswordDialog open={passwordOpen} onOpenChange={setPasswordOpen} />}
      {user && sessionsOpen && <OwnSessionsDialog key={sessionEpoch} onClose={() => setSessionsOpen(false)} />}
    </>
  )
}