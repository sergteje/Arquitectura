import { LanguageSelect } from '@/components/LanguageSelect'
import { t, useUiLocale } from '@/lib/uiText'
import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { TextField } from '@/components/ui/fields'
import { Button } from '@/components/ui/button'
import { PendingButton } from '@/components/ui/pending-button'
import { toast } from 'sonner'
import { Toaster } from '@/components/ui/sonner'
import { AccountRecoveryPanel } from '@/components/auth/AccountRecoveryPanel'
import { readRecoveryLink, type RecoveryMode } from '@/lib/accountRecoveryLink'
import { LogIn, UserPlus, ArrowRight } from 'lucide-react'
import { Background } from '@/components/Background'
import { ThemeToggle } from '@/components/ThemeToggle'
import { APP_NAME, API_BASE } from '@/lib/constants'
import { problemMessage } from '@/lib/problem'
import { isCurrentSession, useAuthStore } from '@/stores/authStore'

interface LoginResponse {
  accessToken: string
  refreshToken: string
  expiresAt: string
  user: { id: number; email: string; firstName: string; lastName: string; emailConfirmed?: boolean }
}

type AuthMode = 'login' | 'register'

export default function Login({ destinationOnAuthentication }: {
  destinationOnAuthentication?: (mode: AuthMode) => string
} = {}) {
  useUiLocale()
  const [mode, setMode] = useState<AuthMode>('login')
  const [recovery, setRecovery] = useState<RecoveryMode | null>(readRecoveryLink)
  const [recoveryVersion, setRecoveryVersion] = useState(0)
  useEffect(() => {
    function clearLink() {
      // The token stays in React memory only; never in storage or a request URL.
      window.history.replaceState(window.history.state, '', window.location.pathname + window.location.search)
    }
    function onHashChange() {
      const link = readRecoveryLink()
      if (!link) return
      setRecovery(link)
      setRecoveryVersion(version => version + 1)
      clearLink()
    }
    // Deep links on initial load and links opened within the same login page.
    if (readRecoveryLink()) clearLink()
    window.addEventListener('hashchange', onHashChange)
    return () => window.removeEventListener('hashchange', onHashChange)
  }, [])
  const [loading, setLoading] = useState(false)

  // Login fields
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')

  // Register fields
  const [firstName, setFirstName] = useState('')
  const [lastName, setLastName] = useState('')
  const [registerEmail, setRegisterEmail] = useState('')
  const [registerPassword, setRegisterPassword] = useState('')

  const navigate = useNavigate()
  
  // Zustand store
  const login = useAuthStore((state) => state.login)

  const handleLogin = async (e: React.SubmitEvent<HTMLFormElement>) => {
    e.preventDefault()
    const epoch = useAuthStore.getState().sessionEpoch
    setLoading(true)
    try {
      const response = await fetch(`${API_BASE}/api/auth/login`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ email, password }),
      })
      const data = await response.json()
      if (!isCurrentSession(epoch)) return
      if (!response.ok) {
        toast.error(problemMessage(data, t('app.loginFailed')))
        return
      }
      const result = data as LoginResponse
      
      const destination = destinationOnAuthentication?.('login') ?? '/'
      // Use Zustand store instead of localStorage
      login({
        user: result.user,
        accessToken: result.accessToken,
        refreshToken: result.refreshToken,
        expiresAt: result.expiresAt,
      })
      
      toast.success(t('app.welcomeBackUser', { name: result.user.firstName }))
      void navigate(destination, { replace: true })
    } catch {
      if (isCurrentSession(epoch)) toast.error(t('app.loginError'))
    } finally {
      setLoading(false)
    }
  }

  const handleRegister = async (e: React.SubmitEvent<HTMLFormElement>) => {
    e.preventDefault()
    const epoch = useAuthStore.getState().sessionEpoch
    setLoading(true)
    try {
      const response = await fetch(`${API_BASE}/api/auth/register`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ email: registerEmail, password: registerPassword, firstName, lastName }),
      })
      const data = await response.json()
      if (!isCurrentSession(epoch)) return
      if (!response.ok) {
        toast.error(problemMessage(data, t('app.registerFailed')))
        return
      }
      const result = data as LoginResponse
      
      const destination = destinationOnAuthentication?.('register') ?? '/'
      // Use Zustand store instead of localStorage
      login({
        user: result.user,
        accessToken: result.accessToken,
        refreshToken: result.refreshToken,
        expiresAt: result.expiresAt,
      })
      
      toast.success(t('app.welcomeUser', { name: result.user.firstName }))
      void navigate(destination, { replace: true })
    } catch {
      if (isCurrentSession(epoch)) toast.error(t('app.registerError'))
    } finally {
      setLoading(false)
    }
  }

  return (
    <Background>
      <header className="sticky top-0 z-50 w-full border-b bg-card text-card-foreground">
        <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-3 px-4 py-3">
          <div className="flex min-w-0 items-center gap-3">
            <div className="flex size-10 shrink-0 items-center justify-center rounded-lg bg-primary text-primary-foreground">
              <svg aria-hidden="true" className="size-5" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2} d="M3 15a4 4 0 004 4h9a5 5 0 10-.1-9.999 5.002 5.002 0 10-9.9 9.999A4 4 0 003 15z" />
              </svg>
            </div>
            <div className="min-w-0">
              <h1 className="text-xl font-semibold tracking-tight break-words">{APP_NAME}</h1>
              <p className="break-words text-xs text-muted-foreground">{t('app.tagline')}</p>
            </div>
          </div>
          <div className="flex items-center gap-2"><LanguageSelect /><ThemeToggle /></div>
        </div>
      </header>

      <main className="mx-auto w-full max-w-6xl px-4 py-8 sm:py-16">
        <Card className="mx-auto w-full max-w-[420px] rounded-lg shadow-sm">
          <CardHeader className="space-y-2 p-4 text-left sm:p-6">
            {!recovery && (
              <div className="mb-3 flex gap-1 rounded-lg bg-muted p-1">
                <Button
                  type="button"
                  variant={mode === 'login' ? 'default' : 'ghost'}
                  aria-pressed={mode === 'login'}
                  onClick={() => { setRecovery(null); setMode('login') }}
                  className="h-auto min-h-9 min-w-0 flex-1 gap-2 whitespace-normal max-sm:min-h-11"
                >
                  <LogIn aria-hidden="true" className="size-4 shrink-0" />{t('app.login')}
                </Button>
                <Button
                  type="button"
                  variant={mode === 'register' ? 'default' : 'ghost'}
                  aria-pressed={mode === 'register'}
                  onClick={() => { setRecovery(null); setMode('register') }}
                  className="h-auto min-h-9 min-w-0 flex-1 gap-2 whitespace-normal max-sm:min-h-11"
                >
                  <UserPlus aria-hidden="true" className="size-4 shrink-0" />{t('app.register')}
                </Button>
              </div>
            )}
            <CardTitle role="heading" aria-level={2} className="text-2xl font-semibold leading-tight">
              {recovery ? t(recovery.kind === 'forgot' ? 'auth.recoveryTitle' : recovery.kind === 'reset' ? 'auth.resetPassword' : 'auth.verifyEmail') : mode === 'login' ? t('app.welcomeBack') : t('app.createAccount')}
            </CardTitle>
            {!recovery && <CardDescription>{mode === 'login' ? t('app.enterCredentials') : t('app.join')}</CardDescription>}
          </CardHeader>

          <CardContent className="p-4 pt-0 sm:p-6 sm:pt-0">
            {recovery ? (
              <AccountRecoveryPanel key={recoveryVersion} mode={recovery} onBack={() => { setRecovery(null); setMode('login') }} />
            ) : mode === 'login' ? (
              <form onSubmit={handleLogin} className="space-y-4">
                <TextField id="email" label={t('app.email')} type="email" autoComplete="email" placeholder={t('app.exampleEmail')}
                  value={email} onChange={(e) => setEmail(e.target.value)} required className="max-sm:min-h-11" />
                <TextField id="password" label={t('app.password')} type="password" autoComplete="current-password"
                  value={password} onChange={(e) => setPassword(e.target.value)} required className="max-sm:min-h-11" />
                <PendingButton type="submit" className="w-full max-sm:min-h-11" pending={loading}>
                  {loading ? t('app.signingIn') : t('app.login')}
                  <ArrowRight aria-hidden="true" className="ml-2 size-4" />
                </PendingButton>
                <Button type="button" variant="link" className="h-auto min-h-11 w-full whitespace-normal"
                  onClick={() => { setPassword(''); setRecovery({ kind: 'forgot' }) }}>
                  {t('auth.forgotPassword')}
                </Button>
              </form>
            ) : (
              <form onSubmit={handleRegister} className="space-y-4">
                <div className="grid gap-3 sm:grid-cols-2">
                  <TextField id="firstName" label={t('app.firstName')} fieldClassName="min-w-0" type="text" placeholder={t('app.exampleFirstName')}
                    value={firstName} onChange={(e) => setFirstName(e.target.value)} required className="max-sm:min-h-11" />
                  <TextField id="lastName" label={t('app.lastName')} fieldClassName="min-w-0" type="text" placeholder={t('app.exampleLastName')}
                    value={lastName} onChange={(e) => setLastName(e.target.value)} required className="max-sm:min-h-11" />
                </div>
                <TextField id="registerEmail" label={t('app.email')} type="email" placeholder={t('app.exampleEmail')}
                  value={registerEmail} onChange={(e) => setRegisterEmail(e.target.value)} required className="max-sm:min-h-11" />
                <TextField id="registerPassword" label={t('app.password')} type="password" autoComplete="new-password"
                  value={registerPassword} onChange={(e) => setRegisterPassword(e.target.value)} required className="max-sm:min-h-11" />
                <PendingButton type="submit" className="w-full max-sm:min-h-11" pending={loading}>
                  {loading ? t('app.creatingAccount') : t('app.createAccount')}
                  <ArrowRight aria-hidden="true" className="ml-2 size-4" />
                </PendingButton>
              </form>
            )}
          </CardContent>
        </Card>
      </main>
      <Toaster />
    </Background>
  )
}
