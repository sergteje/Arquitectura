import type { UiTextKey } from '@/lib/uiText'
import type { OrganizationId } from '@/modules/organizations'
import { canReadDashboard, canReadRequestAudit, canImportRequests, canManageCustomFields } from '@/modules/requests'
import { canReadJobs } from '@/modules/jobs'
import { canReadInbox } from '@/modules/notifications'

export type NavigationGroup = 'home' | 'operations' | 'administration' | 'monitoring' | 'laboratory'

export const navigationGroupLabels: Readonly<Record<NavigationGroup, UiTextKey>> = {
  home: 'nav.home',
  operations: 'nav.group.operations',
  administration: 'nav.group.administration',
  monitoring: 'nav.group.monitoring',
  laboratory: 'nav.group.laboratory',
}

interface GlobalDefinition {
  readonly group: NavigationGroup
  readonly labelKey: UiTextKey
  readonly path: string
}

interface ScopedDefinition {
  readonly group: NavigationGroup
  readonly labelKey: UiTextKey
  readonly segment: string
  readonly allowed: (grants: readonly string[]) => boolean
}

/** Menu visibility is only a UI gate; the server remains the authority. */
export function canReadRequests(grants: readonly string[]) {
  return grants.includes('requests.read') || grants.includes('requests.read.own')
}

const canManageRoles = (grants: readonly string[]) => grants.includes('organizations.roles.manage')
const canManageOrganization = (grants: readonly string[]) => canManageRoles(grants) || grants.includes('organizations.members.manage')
const verifiedMembership = () => true // no additional grant; caller must already have a verified scope

const globalDefinitions = {
  home: { group: 'home', labelKey: 'nav.home', path: '/' },
  organization: { group: 'administration', labelKey: 'organization.title', path: '/organizations' },
  weather: { group: 'laboratory', labelKey: 'weather.title', path: '/laboratory/weather' },
  components: { group: 'laboratory', labelKey: 'suite.title', path: '/laboratory/components' },
} as const satisfies Record<string, GlobalDefinition>

const scopedDefinitions = {
  overview: { group: 'home', labelKey: 'workspace.overview', segment: '', allowed: verifiedMembership },
  requests: { group: 'operations', labelKey: 'labRequests.title', segment: 'requests',
    allowed: (grants: readonly string[]) => canReadRequests(grants) || canManageCustomFields(grants) },
  imports: { group: 'operations', labelKey: 'import.title', segment: 'imports', allowed: canImportRequests },
  admin: { group: 'administration', labelKey: 'organization.adminTitle', segment: 'admin', allowed: canManageOrganization },
  'work-context': { group: 'administration', labelKey: 'work.title', segment: 'work-context', allowed: verifiedMembership },
  settings: { group: 'administration', labelKey: 'settings.title', segment: 'settings', allowed: canManageRoles },
  'document-series': { group: 'administration', labelKey: 'series.title', segment: 'document-series', allowed: canManageRoles },
  dashboard: { group: 'monitoring', labelKey: 'dashboard.title', segment: 'dashboard', allowed: canReadDashboard },
  jobs: { group: 'monitoring', labelKey: 'jobs.title', segment: 'jobs', allowed: canReadJobs },
  inbox: { group: 'monitoring', labelKey: 'inbox.activity', segment: 'inbox', allowed: canReadInbox },
  audit: { group: 'monitoring', labelKey: 'audit.title', segment: 'audit', allowed: canReadRequestAudit },
} as const satisfies Record<string, ScopedDefinition>

export type GlobalRouteId = keyof typeof globalDefinitions
export type ScopedRouteId = keyof typeof scopedDefinitions
export type GlobalRoute = GlobalDefinition & { readonly id: GlobalRouteId }
export type ScopedRoute = ScopedDefinition & { readonly id: ScopedRouteId }

export const globalRoutes: readonly GlobalRoute[] = (Object.keys(globalDefinitions) as GlobalRouteId[])
  .map(id => ({ id, ...globalDefinitions[id] }))
export const scopedRoutes: readonly ScopedRoute[] = (Object.keys(scopedDefinitions) as ScopedRouteId[])
  .map(id => ({ id, ...scopedDefinitions[id] }))

export function isGlobalRouteId(id: string): id is GlobalRouteId {
  return globalRoutes.some(route => route.id === id)
}

export function isScopedRouteId(id: string): id is ScopedRouteId {
  return scopedRoutes.some(route => route.id === id)
}

export function globalPath(id: GlobalRouteId): string {
  return globalDefinitions[id].path
}

// The branded id must be obtained from parseOrganizationId or the verified scope; never coerce to Number.
export function scopedPath(id: ScopedRouteId, organizationId: OrganizationId): string {
  const segment = scopedDefinitions[id].segment
  return globalPath('organization') + '/' + organizationId + (segment ? '/' + segment : '')
}

/** Missing child segment represents the scope summary, unknown segments are not admissible. */
export function getScopedRoute(segment: string | undefined): ScopedRoute | undefined {
  return scopedRoutes.find(route => route.segment === (segment ?? ''))
}

/** null/undefined means no verified membership; [] means verified membership without grants. */
export function canAccessScopedRoute(id: ScopedRouteId, grants: readonly string[] | null | undefined): boolean {
  const route: ScopedDefinition = scopedDefinitions[id]
  return grants != null && route.allowed(grants)
}

export function visibleScopedRoutes(grants: readonly string[] | null | undefined): readonly ScopedRoute[] {
  return grants == null ? [] : scopedRoutes.filter(route => route.allowed(grants))
}
