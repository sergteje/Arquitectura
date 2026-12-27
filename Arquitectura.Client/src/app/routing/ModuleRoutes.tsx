import { useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useOutletContext, useSearchParams } from 'react-router-dom'
import { t, useUiLocale } from '@/lib/uiText'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { OrganizationAdmin, WorkContextPanel, OrganizationSettingsPanel, ConfiguredImportRequestsPanel,
  DocumentSeriesPanel, OrganizationInvitationAcceptance, useOrganizationScope, parsePositiveBigintText,
} from '@/modules/organizations'
import { LabRequestsWorkspace, OrganizationDashboardPanel, OrganizationAuditPanel } from '@/modules/requests'
import { OrganizationInbox, signalRInboxWakeTransport } from '@/modules/notifications'
import { OrganizationJobsPanel } from '@/modules/jobs'
import { WeatherList, WeatherForm, type WeatherForecast } from '@/modules/weather'
import type { FormStatus } from '@/components/common'
import { canReadRequests, globalRoutes, globalPath, scopedPath, type ScopedRouteId } from './navigation'
import { useOpenRequest } from './requestNavigation'
import { ArrowRight, Building2, CloudSun, Blocks } from 'lucide-react'

export interface WorkspaceOutletContext {
  epoch: number
  userId: number
  onStatusChange: (status: FormStatus) => void
  requestLeave: (action: () => void) => void
  clearLeave: () => void
  afterSave: (action: () => void) => void
  refreshAccess: () => void
}
const clean: FormStatus = { dirty: false, saving: false }

export function HomeRoute() {
  useUiLocale()
  return <section className="space-y-4">
    <header>
      <h1 className="text-2xl font-semibold tracking-tight">{t('nav.home')}</h1>
      <p className="mt-1 text-sm text-muted-foreground">{t('organization.description')}</p>
    </header>
    <div className="grid gap-3 sm:grid-cols-2">
      {globalRoutes.filter(route => route.id !== 'home').map(route => {
        const Icon = route.id === 'organization' ? Building2 : route.id === 'components' ? Blocks : CloudSun
        return <Link key={route.id} to={globalPath(route.id)}
          className="group flex min-w-0 items-start gap-3 rounded-lg border bg-card p-4 hover:border-primary focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-2">
          <span className="flex size-10 shrink-0 items-center justify-center rounded-md bg-accent text-accent-foreground"><Icon className="size-5" aria-hidden="true"/></span>
          <div className="min-w-0 flex-1">
            <p className="font-semibold">{t(route.labelKey)}</p>
            <p className="mt-1 text-sm text-muted-foreground">{t(route.id === 'organization' ? 'organization.description' : route.id === 'components' ? 'suite.description' : 'organization.weatherGlobal')}</p>
          </div>
          <ArrowRight className="size-4 shrink-0 text-muted-foreground group-hover:text-primary" aria-hidden="true"/>
        </Link>
      })}
    </div>
  </section>
}

export function OrganizationsRoute() {
  useUiLocale()
  const { epoch, userId, refreshAccess } = useOutletContext<WorkspaceOutletContext>()
  return <section className="rounded-lg border bg-card p-4 space-y-3">
    <h1 className="text-xl font-semibold">{t('organization.title')}</h1>
    <p className="text-sm text-muted-foreground">{t('organization.description')}</p>
    <OrganizationInvitationAcceptance epoch={epoch} userId={userId} onRefreshMemberships={refreshAccess}/>
  </section>
}

export function WeatherRoute() {
  useUiLocale()
  const { onStatusChange, requestLeave, clearLeave } = useOutletContext<WorkspaceOutletContext>()
  const [modalOpen, setModalOpen] = useState(false)
  const [selectedForecast, setSelectedForecast] = useState<WeatherForecast | null>(null)
  const active = useRef(false)
  const cleanup = useRef({ onStatusChange, clearLeave })
  useEffect(() => { cleanup.current = { onStatusChange, clearLeave } }, [onStatusChange, clearLeave])
  useEffect(() => () => {
    if (active.current) { cleanup.current.onStatusChange(clean); cleanup.current.clearLeave() }
  }, [])

  function open(forecast: WeatherForecast | null) {
    active.current = true
    onStatusChange(clean)
    setSelectedForecast(forecast)
    setModalOpen(true)
  }
  function close() {
    active.current = false
    clearLeave()
    setModalOpen(false)
    setSelectedForecast(null)
    onStatusChange(clean)
  }
  const cancel = () => requestLeave(close)
  const isEdit = selectedForecast !== null
  return <div className="space-y-3">
    <p className="text-sm text-muted-foreground">{t('organization.weatherGlobal')}</p>
    <WeatherList onCreate={() => open(null)} onEdit={open}/>
    <Dialog open={modalOpen} onOpenChange={opened => { if (!opened) cancel() }}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>
            {t(isEdit ? 'weather.editForecast' : 'weather.newForecast')}
          </DialogTitle>
          <DialogDescription>
            {t(isEdit ? 'weather.editDescription' : 'weather.createDescription')}
          </DialogDescription>
        </DialogHeader>
        {modalOpen && <WeatherForm forecast={selectedForecast} onCancel={cancel} onSuccess={close} onStatusChange={onStatusChange}/>}
      </DialogContent>
    </Dialog>
  </div>
}

function RequestsRoute() {
  const scope = useOrganizationScope()
  const navigate = useNavigate()
  const [params] = useSearchParams()
  const context = useOutletContext<WorkspaceOutletContext>()
  const openRequest = useOpenRequest()
  const values = params.getAll('requestId')
  const requestId = values.length === 1 && canReadRequests(scope.permissions)
    ? parsePositiveBigintText(values[0]) : null

  function closeRequest(saved: boolean) {
    if (!scope.isCurrent()) return
    const action = () => { void navigate(scopedPath('requests', scope.organizationId), { replace: true }) }
    if (saved) context.afterSave(action)
    else action()
  }

  return <LabRequestsWorkspace requestId={requestId} onOpenRequest={openRequest} onCloseRequest={closeRequest}
    onStatusChange={context.onStatusChange} requestLeave={context.requestLeave} clearLeave={context.clearLeave}/>
}

export function ScopedModuleRoute({ id }: { id: ScopedRouteId }) {
  const context = useOutletContext<WorkspaceOutletContext>()
  const openRequest = useOpenRequest()
  // The composition shell mounts this outlet only after verifying the route's
  // organization AND its exact permission predicate.
  switch (id) {
    case 'overview': return null // verified summary is in the scoped shell
    case 'requests': return <RequestsRoute />
    case 'imports': return <ConfiguredImportRequestsPanel />
    case 'admin': return <OrganizationAdmin defaultOpen onAccessChanged={context.refreshAccess}/>
    case 'work-context': return <WorkContextPanel defaultOpen/>
    case 'settings': return <OrganizationSettingsPanel/>
    case 'document-series': return <DocumentSeriesPanel/>
    case 'dashboard': return <OrganizationDashboardPanel onOpenRequest={openRequest}/>
    case 'jobs': return <OrganizationJobsPanel/>
    case 'inbox': return <OrganizationInbox transport={signalRInboxWakeTransport}/>
    case 'audit': return <OrganizationAuditPanel/>
  }
}
