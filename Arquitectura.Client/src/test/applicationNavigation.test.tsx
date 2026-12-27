import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { StrictMode } from 'react'
import { createMemoryRouter, RouterProvider } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { SessionQueryProvider } from '@/components/SessionQueryProvider'
import { createApplicationRoutes } from '@/app/routing/routes'
import { observeAccountSwitch } from '@/app/routing/sessionNavigation'
import { recognizeStartupDestination } from '@/app/routing/startupIntent'
import { useAuthStore } from '@/stores/authStore'
import { setUiLocale } from '@/lib/uiText'

const north = '9007199254740993'
const other = '9007199254740994'
const requestId = '9223372036854775807'
function login(id = 1) {
  useAuthStore.getState().login({ user: { id, email: 'fixture@example.invalid', firstName: 'Fixture', lastName: 'User', emailConfirmed: true },
    accessToken: 'access-' + id, refreshToken: 'refresh-' + id, expiresAt: new Date(Date.now() + 3600000).toISOString() })
}
function json(value: unknown, status = 200) { return new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } }) }
function path(url: RequestInfo | URL) { return String(url).split('/api/')[1] }
function fixture(initial: string, grants: string[] = []) {
  const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation(async url => {
    const suffix = path(url)
    if (suffix === 'organizations') return json([{ organizationId: north, name: 'North lab' }])
    if (suffix === 'organizations/' + north + '/context') return json({ organizationId: north })
    if (suffix === 'organizations/' + north + '/permissions') return json(grants.map(code => ({ code })))
    if (suffix === 'organizations/' + north + '/work-context')
      return json({ branches: [{ branchId: '1', name: 'North branch', canUse: true }], centers: [], years: [], periods: [], drafts: [], assignments: [] })
    if (suffix === 'organizations/' + north + '/lab-requests/' + requestId) return json({ code: 'LAB_REQUEST_NOT_FOUND' }, 404)
    if (suffix === 'organizations/' + north + '/lab-requests/custom-fields') return json({ schemaVersion: '0000000000000000', fields: [] })
    return json({}, 500)
  })
  const router = createMemoryRouter(createApplicationRoutes(), { initialEntries: [initial] })
  const stop = observeAccountSwitch(() => { void router.navigate('/', { replace: true }) })
  stops.push(stop)
  render(<StrictMode><SessionQueryProvider><RouterProvider router={router}/></SessionQueryProvider></StrictMode>)
  const calls = () => fetch.mock.calls.map(([url]) => path(url))
  return { router, calls, fetch }
}
const stops: (() => void)[] = []
beforeEach(() => { setUiLocale('es-ES'); login() })
afterEach(() => {
  cleanup(); stops.splice(0).forEach(stop => stop()); vi.restoreAllMocks(); useAuthStore.getState().logout()
})

describe('routed application scope', () => {
  it('mounts the component suite as a global route and never requests module data', async () => {
    const { router, calls } = fixture('/')
    await screen.findByRole('heading', { name: 'Inicio' })
    fireEvent.click(screen.getByRole('navigation', { name: 'Menú de módulos' }).querySelector('a[href="/laboratory/components"]')!)
    expect(await screen.findByRole('heading', { name: 'Suite de componentes' })).toBeVisible()
    expect(router.state.location.pathname).toBe('/laboratory/components')
    expect(screen.getByLabelText('Empresa')).toHaveValue('')
    expect(calls().every(value => value === 'organizations')).toBe(true)
    const actions = screen.getByRole('region', { name: 'Botones y acciones' })
    expect(actions).toBeVisible()
    await act(() => router.navigate('/'))
    expect(screen.queryByRole('heading', { name: 'Suite de componentes' })).not.toBeInTheDocument()
    expect(recognizeStartupDestination('/laboratory/components', '?unexpected=value')).toBe('/laboratory/components')
  })

  it('starts on neutral home with memberships only and no inactive modules', async () => {
    const { calls } = fixture('/')
    expect(await screen.findByRole('heading', { name: 'Inicio' })).toBeVisible()
    await screen.findByRole('option', { name: 'North lab' })
    expect(screen.getByLabelText('Empresa')).toHaveValue('')
    expect(screen.queryByText('Contexto de empresa verificado')).not.toBeInTheDocument()
    expect(calls().every(value => value === 'organizations')).toBe(true)
    expect(screen.queryByRole('heading', { name: 'Pronósticos del tiempo' })).not.toBeInTheDocument()
  })

  it('does not resolve a direct nonmember URL or mount restricted modules', async () => {
    const { router, calls } = fixture('/organizations/' + other + '/requests')
    expect(await screen.findByRole('alert')).toHaveTextContent('No tienes permiso para esta acción en la empresa.')
    expect(router.state.location.pathname).toBe('/organizations/' + other + '/requests')
    expect(calls().every(value => value === 'organizations')).toBe(true)
    expect(screen.queryByRole('region', { name: 'Solicitudes de laboratorio' })).not.toBeInTheDocument()
  })

  it('verifies a member with no grants but denies a direct restricted route', async () => {
    const { calls } = fixture('/organizations/' + north + '/requests')
    expect(await screen.findByText('Identificador: ' + north)).toBeVisible()
    expect(await screen.findByRole('alert')).toHaveTextContent('No tienes permiso para esta acción en la empresa.')
    expect(screen.queryByRole('link', { name: 'Solicitudes de laboratorio' })).not.toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Solicitudes de laboratorio' })).not.toBeInTheDocument()
    expect(calls().every(value => ['organizations', 'organizations/' + north + '/context',
      'organizations/' + north + '/permissions'].includes(value))).toBe(true)
  })

  it('revalidates membership before rejecting a direct route against a stale cached list', async () => {
    const { router, fetch } = fixture('/')
    await screen.findByRole('option', { name: 'North lab' })
    fetch.mockImplementation(async url => {
      const suffix = path(url)
      if (suffix === 'organizations') return json([
        { organizationId: north, name: 'North lab' }, { organizationId: other, name: 'New membership' },
      ])
      if (suffix === 'organizations/' + other + '/context') return json({ organizationId: other })
      if (suffix === 'organizations/' + other + '/permissions') return json([])
      return json({}, 500)
    })
    await act(() => router.navigate('/organizations/' + other))
    expect(await screen.findByText('Identificador: ' + other)).toBeVisible()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(screen.getByLabelText('Empresa')).toHaveValue(other)
  })

  it('only mounts the active WorkContext route, reuses same organization lease, and drops inactive DOM', async () => {
    const { router, calls } = fixture('/organizations/' + north)
    expect(await screen.findByText('Identificador: ' + north)).toBeVisible()
    expect(screen.queryByRole('button', { name: 'Contexto de trabajo' })).not.toBeInTheDocument()
    expect(calls().some(value => value.endsWith('/work-context'))).toBe(false)
    const contextReads = calls().filter(value => value.endsWith('/context')).length
    fireEvent.click(screen.getByRole('link', { name: 'Contexto de trabajo' }))
    expect(await screen.findByRole('option', { name: 'North branch' })).toBeVisible()
    expect(router.state.location.pathname).toBe('/organizations/' + north + '/work-context')
    expect(calls().filter(value => value.endsWith('/context')).length).toBe(contextReads)
    fireEvent.click(screen.getByRole('link', { name: 'Resumen' }))
    expect(screen.queryByRole('option', { name: 'North branch' })).not.toBeInTheDocument()
    const count = calls().filter(value => value.endsWith('/work-context')).length
    fireEvent.click(screen.getByRole('link', { name: 'Inicio' }))
    expect(await screen.findByRole('heading', { name: 'Inicio' })).toBeVisible()
    expect(calls().filter(value => value.endsWith('/work-context')).length).toBe(count)
    expect(screen.getByLabelText('Empresa')).toHaveValue('')
    expect(screen.queryByText('Identificador: ' + north)).not.toBeInTheDocument()
  })

  it('validates a routed requestId and only fetches the exact BIGINT after scope verification', async () => {
    const { router, calls } = fixture('/organizations/' + north + '/requests?requestId=01', ['requests.read'])
    await screen.findByRole('region', { name: 'Solicitudes de laboratorio' })
    const detail = 'organizations/' + north + '/lab-requests/' + requestId
    expect(calls().some(value => value.includes('/lab-requests/'))).toBe(false)
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    await act(() => router.navigate('/organizations/' + north + '/requests?requestId=' + requestId))
    await waitFor(() => expect(calls()).toContain(detail))
    expect(await screen.findByRole('dialog')).toBeVisible()
    expect(calls().indexOf(detail)).toBeGreaterThan(calls().indexOf('organizations/' + north + '/permissions'))
    await act(() => router.navigate('/organizations/' + north + '/requests'))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('cancels a dirty routed editor departure and confirms it only once', async () => {
    const { router } = fixture('/organizations/' + north + '/requests', ['requests.read', 'requests.write', 'requests.notes.read'])
    fireEvent.click(await screen.findByRole('button', { name: 'Nueva solicitud' }))
    const subject = await screen.findByLabelText('Asunto')
    fireEvent.change(subject, { target: { value: 'Unsaved request' } })
    await act(() => router.navigate('/organizations/' + north))
    const keep = await screen.findByRole('button', { name: 'Seguir editando' })
    expect(router.state.location.pathname).toBe('/organizations/' + north + '/requests')
    fireEvent.click(keep)
    expect(subject).toHaveValue('Unsaved request')
    await act(() => router.navigate('/organizations/' + north))
    fireEvent.click(await screen.findByRole('button', { name: 'Descartar cambios' }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/organizations/' + north))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Descartar cambios' })).not.toBeInTheDocument()
  })

  it('account replacement clears the routed organization even if the second user has membership', async () => {
    const { router } = fixture('/organizations/' + north)
    await screen.findByText('Identificador: ' + north)
    act(() => login(2))
    expect(await screen.findByRole('heading', { name: 'Inicio' })).toBeVisible()
    expect(router.state.location.pathname).toBe('/')
    expect(screen.getByLabelText('Empresa')).toHaveValue('')
    expect(screen.queryByText('Identificador: ' + north)).not.toBeInTheDocument()
  })
})

describe('one-time startup destination validation', () => {
  it('accepts only canonical recognized internal routes and request identifiers', () => {
    expect(recognizeStartupDestination('/organizations/' + north + '/requests', '?requestId=' + requestId)).toBe('/organizations/' + north + '/requests?requestId=' + requestId)
    expect(recognizeStartupDestination('/laboratory/weather', '?returnTo=https://example.invalid')).toBe('/laboratory/weather')
    expect(recognizeStartupDestination('/organizations/' + north + '/requests', '?requestId=01')).toBe('/organizations/' + north + '/requests')
    expect(recognizeStartupDestination('/organizations/' + north + '/requests', '?requestId=1&requestId=2')).toBe('/organizations/' + north + '/requests')
    for (const invalid of ['//example.invalid', '/organizations/01/requests', '/organizations/9223372036854775808', '/organizations/1/unknown', '/login', '/organizations/1/requests/2'])
      expect(recognizeStartupDestination(invalid, '')).toBeNull()
  })
})
