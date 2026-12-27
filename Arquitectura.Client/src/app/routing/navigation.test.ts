import { describe, expect, it } from 'vitest'
import { parseOrganizationId, parsePositiveBigintText } from '@/modules/organizations'
import {
  canAccessScopedRoute, canReadRequests, getScopedRoute, globalPath, globalRoutes, isGlobalRouteId,
  isScopedRouteId, scopedPath, scopedRoutes, visibleScopedRoutes,
} from './navigation'

const ids = (grants: readonly string[] | null | undefined) => visibleScopedRoutes(grants).map(route => route.id)

describe('ERP shell navigation registry', () => {
  it('keeps global authenticated destinations separate from organization scope', () => {
    expect(globalRoutes.map(({id, path}) => [id, path])).toEqual([
      ['home', '/'], ['organization', '/organizations'], ['weather', '/laboratory/weather'],
      ['components', '/laboratory/components'],
    ])
    expect(globalPath('weather')).toBe('/laboratory/weather')
    expect(globalPath('components')).toBe('/laboratory/components')
    expect(isGlobalRouteId('components')).toBe(true)
    expect(isScopedRouteId('components')).toBe(false)
    expect(isGlobalRouteId('weather')).toBe(true)
    expect(isGlobalRouteId('requests')).toBe(false)
    expect(isGlobalRouteId('constructor')).toBe(false)
    expect(isScopedRouteId('weather')).toBe(false)
    expect(isScopedRouteId('constructor')).toBe(false)
    expect(isScopedRouteId('requests')).toBe(true)
    expect(new Set(scopedRoutes.map(route => route.segment)).size).toBe(scopedRoutes.length)
  })

  it('round-trips an exact SQL BIGINT id and resolves only known scoped segments', () => {
    const id = parseOrganizationId('9223372036854775807')
    expect(id).not.toBeNull()
    if (!id) throw new Error('Expected valid organization fixture')
    expect(scopedPath('overview', id)).toBe('/organizations/9223372036854775807')
    expect(scopedPath('requests', id)).toBe('/organizations/9223372036854775807/requests')
    for (const route of scopedRoutes) expect(getScopedRoute(route.segment)?.id).toBe(route.id)
    expect(getScopedRoute(undefined)?.id).toBe('overview')
    expect(getScopedRoute('unknown')).toBeUndefined()
    expect(getScopedRoute('/requests')).toBeUndefined()
    expect(getScopedRoute('requests/other')).toBeUndefined()
    for (const invalid of ['0', '01', '-1', '+1', '9223372036854775808', '1e3', ' 1', '1%2F2', 42])
      expect(parseOrganizationId(invalid)).toBeNull()
    expect(parsePositiveBigintText('9007199254740993')).toBe('9007199254740993')
  })

  it('never exposes scoped routes without a verified membership', () => {
    expect(ids(null)).toEqual([])
    expect(ids(undefined)).toEqual([])
    for (const route of scopedRoutes) {
      expect(canAccessScopedRoute(route.id, null)).toBe(false)
      expect(canAccessScopedRoute(route.id, undefined)).toBe(false)
    }
    // A verified membership without grants keeps only the scope summary and work context.
    expect(ids([])).toEqual(['overview', 'work-context'])
    expect(canAccessScopedRoute('work-context', [])).toBe(true)
  })

  it('uses the existing read and custom field gates without treating custom schema as readable requests', () => {
    for (const read of ['requests.read', 'requests.read.own']) {
      expect(canReadRequests([read])).toBe(true)
      expect(ids([read])).toEqual(['overview', 'requests', 'work-context', 'dashboard'])
    }
    expect(canReadRequests(['requests.customFields.manage'])).toBe(false)
    expect(ids(['requests.customFields.manage'])).toEqual(['overview', 'requests', 'work-context'])
    expect(ids(['requests.write'])).toEqual(['overview', 'work-context'])
  })

  it('retains the independent role/member management and job permissions', () => {
    expect(ids(['organizations.members.manage'])).toEqual(['overview', 'admin', 'work-context'])
    expect(ids(['organizations.roles.manage'])).toEqual(['overview', 'admin', 'work-context', 'settings', 'document-series'])
    expect(ids(['jobs.read'])).toEqual(['overview', 'work-context', 'jobs'])
    expect(ids(['documents.read'])).toEqual(['overview', 'work-context'])
  })

  it('requires both request readership and the corresponding audit/inbox grant', () => {
    for (const grant of ['requests.audit.read', 'notifications.read.own']) {
      expect(ids([grant])).toEqual(['overview', 'work-context'])
      for (const read of ['requests.read', 'requests.read.own']) {
        expect(canAccessScopedRoute(grant === 'requests.audit.read' ? 'audit' : 'inbox', [grant, read])).toBe(true)
      }
    }
    expect(ids(['requests.read', 'notifications.read.own'])).toEqual(['overview', 'requests', 'work-context', 'dashboard', 'inbox'])
    expect(ids(['requests.read.own', 'requests.audit.read'])).toEqual(['overview', 'requests', 'work-context', 'dashboard', 'audit'])
  })

  it('requires all current import grants and does not infer a grant from another route', () => {
    const required = ['documents.write', 'documents.read', 'requests.read', 'requests.write', 'requests.notes.read']
    expect(canAccessScopedRoute('imports', required)).toBe(true)
    for (const grant of required) expect(canAccessScopedRoute('imports', required.filter(item => item !== grant))).toBe(false)
    expect(canAccessScopedRoute('imports', [...required.filter(item => item !== 'requests.read'), 'requests.read.own'])).toBe(false)
    expect(canAccessScopedRoute('imports', ['organizations.roles.manage'])).toBe(false)
  })

  it('filters stored route ids by current grants and does not retain prior organization access', () => {
    const previousGrants = ['organizations.roles.manage', 'jobs.read', 'requests.read']
    const stored = ['settings', 'jobs', 'requests', 'unknown']
    const previousVisible = new Set(ids(previousGrants))
    expect(stored.filter(id => isScopedRouteId(id) && previousVisible.has(id))).toEqual(['settings', 'jobs', 'requests'])
    const newVisible = new Set(ids(['requests.read.own']))
    expect(stored.filter(id => isScopedRouteId(id) && newVisible.has(id))).toEqual(['requests'])
  })
})
