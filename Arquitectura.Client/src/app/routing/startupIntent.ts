import { parseOrganizationId, parsePositiveBigintText } from '@/modules/organizations'
import { globalRoutes, globalPath, getScopedRoute, scopedPath } from './navigation'

/** Only canonical, recognized application paths can become a one-time login intent. */
export function recognizeStartupDestination(pathname: string, search: string): string | null {
  const global = globalRoutes.find(route => route.path === pathname)
  if (global) return globalPath(global.id)
  const parts = pathname.split('/')
  if (parts.length < 3 || parts.length > 4 || parts[0] !== '' || parts[1] !== 'organizations') return null
  const organizationId = parseOrganizationId(parts[2])
  const route = getScopedRoute(parts[3])
  if (!organizationId || !route) return null
  const path = scopedPath(route.id, organizationId)
  if (route.id !== 'requests') return path
  const ids = new URLSearchParams(search).getAll('requestId')
  const id = ids.length === 1 ? parsePositiveBigintText(ids[0]) : null
  return id ? `${path}?requestId=${id}` : path
}

// In-memory only. Full reload requires login; no prior authenticated account
// supplies the intent. Explicit login just after initial app boot may consume
// a recognized URL once, and the scoped shell still verifies grants afresh.
let initialIntent = typeof window !== 'undefined'
  ? recognizeStartupDestination(window.location.pathname, window.location.search) : null
let acceptedIntent: string | null = null

export function acceptLoginDestination(mode: 'login' | 'register', epoch: number) {
  acceptedIntent = mode === 'login' && epoch === 0 ? initialIntent : null
  initialIntent = null
  return acceptedIntent ?? '/'
}

export function authenticatedLoginDestination(epoch: number) {
  return epoch === 1 ? acceptedIntent ?? '/' : '/'
}

export function clearStartupIntent() {
  initialIntent = null
  acceptedIntent = null
}
