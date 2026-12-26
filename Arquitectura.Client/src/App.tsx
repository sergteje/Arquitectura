import { useUiLocale, t } from '@/lib/uiText'
import { useRef, useState } from 'react'
import { createBrowserRouter, RouterProvider, Navigate } from 'react-router-dom'
import { LabRequestsWorkspace, type LabRequestsWorkspaceHandle } from '@/components/requests/LabRequestsWorkspace'
import { OrganizationDashboardPanel } from '@/components/requests/OrganizationDashboardPanel'
import { canReadDashboard } from '@/services/labRequestDashboardApi'
import { OrganizationAuditPanel } from '@/components/requests/OrganizationAuditPanel'
import { canReadRequestAudit } from '@/services/labRequestAuditApi'
import { ConfiguredImportRequestsPanel, OrganizationSettingsPanel } from '@/components/organizations/OrganizationSettingsPanel'
import { OrganizationJobsPanel } from '@/components/jobs/OrganizationJobsPanel'
import { OrganizationWorkspace } from '@/components/organizations/OrganizationWorkspace'
import { DocumentSeriesPanel } from '@/components/organizations/DocumentSeriesPanel'
import { useOrganizationScope } from '@/components/organizations/organizationScope'
import { canReadJobs } from '@/services/organizationJobsApi'
import { canReadInbox } from '@/services/organizationNotificationsApi'
import { canImportRequests } from '@/services/requestImportsApi'
import { canManageCustomFields } from '@/services/labRequestsApi'
import { WorkspaceShell, type WorkspaceSection, type WorkspaceShellHandle } from '@/components/workspace/WorkspaceShell'
import { RequestSearch } from '@/components/workspace/RequestSearch'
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

function ScopedModules({onStatusChange, requestLeave, clearLeave}: {
  onStatusChange:(status:FormStatus)=>void;requestLeave:(action:()=>void)=>void;clearLeave:()=>void
}) {
  const scope=useOrganizationScope()
  const requests=useRef<LabRequestsWorkspaceHandle>(null)
  const shell=useRef<WorkspaceShellHandle>(null)
  const grants=scope.permissions
  const canReadRequests=grants.includes('requests.read')||grants.includes('requests.read.own')
  const sections:WorkspaceSection[]=[]
  if(canReadInbox(grants))sections.push({id:'inbox',label:'inbox.activity',content:<OrganizationInbox transport={signalRInboxWakeTransport}/>})
  if(canReadRequests||canManageCustomFields(grants))sections.push({id:'requests',label:'labRequests.title',content:<LabRequestsWorkspace ref={requests} onStatusChange={onStatusChange} requestLeave={requestLeave} clearLeave={clearLeave}/>})
  if(canReadDashboard(grants))sections.push({id:'dashboard',label:'dashboard.title',content:<OrganizationDashboardPanel onOpenRequest={id=>shell.current?.navigate('requests',()=>requests.current?.openRequest(id))}/>})
  if(canReadRequestAudit(grants))sections.push({id:'audit',label:'audit.title',content:<OrganizationAuditPanel/>})
  if(canImportRequests(grants))sections.push({id:'imports',label:'import.title',content:<ConfiguredImportRequestsPanel/>})
  if(grants.includes('organizations.roles.manage'))sections.push({id:'settings',label:'settings.title',content:<OrganizationSettingsPanel/>})
  if(grants.includes('organizations.roles.manage'))sections.push({id:'document-series',label:'series.title',content:<DocumentSeriesPanel/>})
  if(canReadJobs(grants))sections.push({id:'jobs',label:'jobs.title',content:<OrganizationJobsPanel/>})
  if(!sections.length)return null
  return <WorkspaceShell ref={shell} compact sections={sections} storageKey={`arquitectura-workspace-favorites:${scope.userId}:${scope.organizationId}`}
    requestLeave={requestLeave} toolbar={canReadRequests?navigate=><RequestSearch onOpen={id=>navigate('requests',()=>requests.current?.openRequest(id))}/>:undefined}/>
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
      
      <main className="container mx-auto py-8 px-4 max-w-screen-2xl relative">
        <WorkspaceShell key={epoch} storageKey={`arquitectura-workspace-favorites:${user?.id}:global`} requestLeave={guard.requestLeave} sections={[
          {id:'organization',label:'organization.title',content:<OrganizationWorkspace requestLeave={guard.requestLeave}><ScopedModules onStatusChange={setRequestStatus} requestLeave={guard.requestLeave} clearLeave={guard.cancelLeave}/></OrganizationWorkspace>},
          {id:'weather',label:'weather.title',content:<div className="space-y-3"><p className="text-sm text-muted-foreground">{t('organization.weatherGlobal')}</p><WeatherList onCreate={handleCreate} onEdit={handleEdit}/></div>},
        ]}/>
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