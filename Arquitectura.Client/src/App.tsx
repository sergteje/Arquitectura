import { useUiLocale, t } from '@/lib/uiText'
import { useState } from 'react'
import { createBrowserRouter, RouterProvider, Navigate } from 'react-router-dom'
import { LabRequestsWorkspace } from '@/components/requests/LabRequestsWorkspace'
import { ImportRequestsPanel } from '@/components/requests/ImportRequestsPanel'
import { OrganizationJobsPanel } from '@/components/jobs/OrganizationJobsPanel'
import { OrganizationWorkspace } from '@/components/organizations/OrganizationWorkspace'
import { OrganizationInbox } from '@/components/notifications/OrganizationInbox'
import { signalRInboxWakeTransport } from '@/components/notifications/signalRInboxWakeTransport'
import { WeatherList } from './pages/WeatherList'
import { WeatherForm } from './pages/WeatherForm'
import Login from './pages/Login'
import type { WeatherForecast } from './services/weatherApi'
import { Dialog, DialogContent, DialogHeader, DialogTitle, DialogDescription } from '@/components/ui/dialog'
import { Toaster } from '@/components/ui/sonner'
import { useTheme } from '@/lib/theme'
import { Background } from '@/components/Background'
import { Header } from '@/components/Header'
import { FormLeaveConfirmation, useFormLeaveGuard, type FormStatus } from '@/components/common'
import { revokeSession, isCurrentSession, useAuthStore } from '@/stores/authStore'

// Protected route wrapper - uses Zustand store
function ProtectedRoute({ children }: { children: React.ReactNode }) {
  const isAuthenticated = useAuthStore((state) => state.isAuthenticated)
  
  if (!isAuthenticated) {
    return <Navigate to="/login" replace />
  }
  return <>{children}</>
}

// Login page - redirect if already authenticated
function LoginPage() {
  const isAuthenticated = useAuthStore((state) => state.isAuthenticated)
  
  if (isAuthenticated) {
    return <Navigate to="/" replace />
  }
  return <Login />
}

function AppContent() {
  useUiLocale()
  const [modalOpen, setModalOpen] = useState(false)
  const [formStatus, setFormStatus] = useState<FormStatus>({ dirty: false, saving: false })
  const [requestStatus, setRequestStatus] = useState<FormStatus>({ dirty: false, saving: false })
  const [selectedForecast, setSelectedForecast] = useState<WeatherForecast | null>(null)
  const user = useAuthStore((state) => state.user)
  const { resolvedTheme } = useTheme()
  const epoch = useAuthStore(state => state.sessionEpoch)
  const guard = useFormLeaveGuard(modalOpen ? formStatus : requestStatus,
    () => isCurrentSession(epoch) && useAuthStore.getState().isAuthenticated)

  const isEditMode = selectedForecast !== null

  const handleCreate = () => {
    setSelectedForecast(null)
    setFormStatus({ dirty: false, saving: false })
    setModalOpen(true)
  }

  const handleEdit = (forecast: WeatherForecast) => {
    setSelectedForecast(forecast)
    setFormStatus({ dirty: false, saving: false })
    setModalOpen(true)
  }

  const closeEditor = () => {
    guard.cancelLeave()
    setModalOpen(false)
    setSelectedForecast(null)
    setFormStatus({ dirty: false, saving: false })
  }

  // Successful saves close directly, never through an unsaved-changes prompt.
  const handleSuccess = closeEditor
  const handleCancel = () => guard.requestLeave(closeEditor)

  const handleLogout = () => {
    guard.requestLeave(() => { void revokeSession() })
  }

  return (
    <Background>
      <Header user={user ? { firstName: user.firstName, lastName: user.lastName, emailConfirmed: user.emailConfirmed } : null} onLogout={handleLogout} />
      
      <main className="container mx-auto py-8 px-4 max-w-6xl relative">
        <div className="space-y-6 animate-in fade-in zoom-in-95 duration-500">
          <OrganizationWorkspace><OrganizationInbox transport={signalRInboxWakeTransport} /><LabRequestsWorkspace onStatusChange={setRequestStatus} requestLeave={guard.requestLeave} clearLeave={guard.cancelLeave} /><ImportRequestsPanel /><OrganizationJobsPanel /></OrganizationWorkspace>
          <p className="text-sm text-muted-foreground">{t('organization.weatherGlobal')}</p>
          <WeatherList onCreate={handleCreate} onEdit={handleEdit} />
        </div>
      </main>

      <Dialog open={modalOpen} onOpenChange={(open) => !open && handleCancel()}>
        <DialogContent className={resolvedTheme === 'dark' ? 'bg-slate-900 border-slate-700' : 'bg-white border-slate-300'}>
          <DialogHeader>
            <DialogTitle className={resolvedTheme === 'dark' ? 'text-white' : 'text-slate-950'}>
              {isEditMode ? t('weather.editForecast') : t('weather.newForecast')}
            </DialogTitle>
            <DialogDescription className={resolvedTheme === 'dark' ? 'text-slate-400' : 'text-slate-700'}>
              {isEditMode ? t('weather.editDescription') : t('weather.createDescription')}
            </DialogDescription>
          </DialogHeader>
          <WeatherForm forecast={selectedForecast} onCancel={handleCancel} onSuccess={handleSuccess} onStatusChange={setFormStatus} />
        </DialogContent>
      </Dialog>

      <FormLeaveConfirmation guard={guard} isDark={resolvedTheme === 'dark'} />
      <Toaster />
    </Background>
  )
}

const router = createBrowserRouter([
  { path: '/login', element: <LoginPage /> },
  { path: '/*', element: <ProtectedRoute><AppContent /></ProtectedRoute> },
])

function App() {
  return <RouterProvider router={router} />
}

export default App