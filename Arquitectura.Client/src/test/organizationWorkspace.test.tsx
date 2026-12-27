import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { StrictMode } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { SessionQueryProvider } from '@/components/SessionQueryProvider'
import { OrganizationNavigationHarness } from './organizationNavigationTestHarness'
import { runInOrganization, useOrganizationQuery, useOrganizationScope, type OrganizationScope } from '@/components/organizations/organizationScope'
import { organizationFailure, organizationsApi, parseOrganizationId } from '@/services/organizationsApi'
import { useAuthStore } from '@/stores/authStore'

const north = '9007199254740993'
const south = '9007199254740994'
const members = [
  { organizationId: north, name: 'North lab' },
  { organizationId: south, name: 'South lab' },
]

function login(id = 1) {
  useAuthStore.getState().login({
    user: { id, email: 'fixture@example.invalid', firstName: 'Fixture', lastName: 'User' },
    accessToken: 'access-' + id,
    refreshToken: 'refresh-' + id,
    expiresAt: new Date(Date.now() + 3600000).toISOString(),
  })
}
function json(value: unknown, status = 200) {
  return new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
}
function fixture(children?: React.ReactNode) {
  return render(<StrictMode><SessionQueryProvider><OrganizationNavigationHarness>{children}</OrganizationNavigationHarness></SessionQueryProvider></StrictMode>)
}
async function select(id: string) {
  await screen.findByRole('option', { name: id === north ? 'North lab' : 'South lab' })
  fireEvent.change(screen.getByLabelText('Empresa'), { target: { value: id } })
}
function path(url: RequestInfo | URL) {
  return String(url).split('/api/organizations')[1]
}

beforeEach(() => login())
afterEach(() => { cleanup(); vi.restoreAllMocks(); useAuthStore.getState().logout() })

describe('organization workspace', () => {
  it('preserves canonical BIGINT strings and rejects malformed/number identifiers', () => {
    expect(parseOrganizationId(north)).toBe(north)
    expect(parseOrganizationId('9223372036854775807')).toBe('9223372036854775807')
    for (const invalid of [0, Number(north), '0', '-1', '+1', '01', ' 1', '9223372036854775808', '12345678901234567890', '1e3']) {
      expect(parseOrganizationId(invalid)).toBeNull()
    }
  })

  it('does not infer membership or pick a default scope', async () => {
    const fetch = vi.spyOn(globalThis, 'fetch').mockResolvedValue(json([]))
    fixture()
    expect(await screen.findByText('No tienes pertenencias activas a ninguna empresa.')).toBeVisible()
    expect(screen.getByLabelText('Empresa')).toHaveValue('')
    expect(screen.queryByText('Contexto de empresa verificado')).not.toBeInTheDocument()
    expect(fetch.mock.calls.every(([url]) => path(url) === '')).toBe(true)
  })

  it('cancels a pending scope resolution when switching and ignores late responses', async () => {
    const late = Promise.withResolvers<Response>()
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation((url) => {
      const suffix = path(url)
      if (suffix === '') return Promise.resolve(json(members))
      if (suffix === '/' + north + '/context') return late.promise
      if (suffix === '/' + south + '/context') return Promise.resolve(json({ organizationId: south }))
      if (suffix === '/' + south + '/permissions') return Promise.resolve(json([{ code: 'documents.read' }]))
      return Promise.reject(new Error('Unexpected request'))
    })
    fixture()
    await select(north)
    await waitFor(() => expect(fetch.mock.calls.some(([url]) => path(url) === '/' + north + '/context')).toBe(true))
    await select(south)
    expect(await screen.findByText('documents.read')).toBeVisible()
    const old = fetch.mock.calls.find(([url]) => path(url) === '/' + north + '/context')
    expect(old?.[1]?.signal?.aborted).toBe(true)
    await act(async () => late.resolve(json({ organizationId: north })))
    expect(fetch.mock.calls.some(([url]) => path(url) === '/' + north + '/permissions')).toBe(false)
    expect(screen.getByText('Identificador: ' + south)).toBeVisible()
    expect(screen.queryByText('Identificador: ' + north)).not.toBeInTheDocument()
  })

  it('isolates scoped query data and late results, including StrictMode lifecycle replay', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation((url) => {
      const suffix = path(url)
      if (suffix === '') return Promise.resolve(json(members))
      if (suffix.endsWith('/context')) return Promise.resolve(json({ organizationId: suffix.split('/')[1] }))
      return Promise.resolve(json([{ code: 'requests.read' }]))
    })
    const old = Promise.withResolvers<string>()
    const load = vi.fn((id: string, _signal: AbortSignal) => id === north ? old.promise : Promise.resolve('South scoped view'))
    function ScopedViews() {
      const scope = useOrganizationScope()
      const query = useOrganizationQuery(['views'], (_, signal) => load(scope.organizationId, signal))
      return <div>{query.data}</div>
    }
    fixture(<ScopedViews />)
    await select(north)
    await waitFor(() => expect(load).toHaveBeenCalled())
    await select(south)
    expect(await screen.findByText('South scoped view')).toBeVisible()
    await act(async () => old.resolve('North late view'))
    expect(load.mock.calls.find(([id]) => id === north)?.[1].aborted).toBe(true)
    expect(screen.queryByText('North late view')).not.toBeInTheDocument()
  })

  it('revokes an inaccessible context and requires explicit reselection even after membership returns', async () => {
    let list = members
    let revoked = false
    vi.spyOn(globalThis, 'fetch').mockImplementation((url) => {
      const suffix = path(url)
      if (suffix === '') return Promise.resolve(json(list))
      if (revoked) return Promise.resolve(json({}, 404))
      if (suffix.endsWith('/context')) return Promise.resolve(json({ organizationId: suffix.split('/')[1] }))
      return Promise.resolve(json([{ code: 'requests.read' }]))
    })
    fixture()
    await select(north)
    expect(await screen.findByText('requests.read')).toBeVisible()
    revoked = true
    list = [members[1]]
    fireEvent.click(screen.getByRole('button', { name: 'Actualizar empresas y permisos' }))
    expect(await screen.findByText(/El contexto no está disponible/)).toBeVisible()
    expect(screen.queryByText('requests.read')).not.toBeInTheDocument()
    revoked = false
    list = members
    fireEvent.click(screen.getByRole('button', { name: 'Actualizar empresas y permisos' }))
    await screen.findByRole('option', { name: 'North lab' })
    expect(screen.getByLabelText('Empresa')).toHaveValue('')
    expect(screen.queryByText('Contexto de empresa verificado')).not.toBeInTheDocument()
    await select(north)
    expect(await screen.findByText('requests.read')).toBeVisible()
  })

  it('clears permissions immediately on login to another session and never auto-selects', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation((url) => {
      const suffix = path(url)
      if (suffix === '') return Promise.resolve(json(members))
      if (suffix.endsWith('/context')) return Promise.resolve(json({ organizationId: suffix.split('/')[1] }))
      return Promise.resolve(json([{ code: 'requests.read' }]))
    })
    fixture()
    await select(north)
    expect(await screen.findByText('requests.read')).toBeVisible()
    act(() => login(2))
    expect(screen.queryByText('requests.read')).not.toBeInTheDocument()
    await screen.findByRole('option', { name: 'North lab' })
    expect(screen.getByLabelText('Empresa')).toHaveValue('')
  })

  it('fails closed when the context response is mismatched and does not request permissions', async () => {
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation((url) => {
      return Promise.resolve(path(url) === '' ? json(members) : json({ organizationId: south }))
    })
    fixture()
    await select(north)
    expect(await screen.findByText('No se pudo verificar el contexto de empresa.')).toBeVisible()
    expect(screen.queryByText('Contexto de empresa verificado')).not.toBeInTheDocument()
    expect(fetch.mock.calls.some(([url]) => path(url).endsWith('/permissions'))).toBe(false)
  })

  it('refreshes permissions and discards scoped data on grant changes', async () => {
    let code = 'requests.read'
    vi.spyOn(globalThis, 'fetch').mockImplementation((url) => {
      const suffix = path(url)
      if (suffix === '') return Promise.resolve(json(members))
      if (suffix.endsWith('/context')) return Promise.resolve(json({ organizationId: north }))
      return Promise.resolve(json([{ code }]))
    })
    const read = Promise.withResolvers<string>()
    const load = vi.fn((permissions: readonly string[], _signal: AbortSignal) => permissions.includes('requests.read')
      ? read.promise : Promise.resolve('Read-only documents fixture'))
    function ScopedViews() {
      const scope = useOrganizationScope()
      const query = useOrganizationQuery(['views'], (_, signal) => load(scope.permissions, signal))
      return <div>{query.data}</div>
    }
    fixture(<ScopedViews />)
    await select(north)
    await waitFor(() => expect(load).toHaveBeenCalled())
    code = 'documents.read'
    fireEvent.click(screen.getByRole('button', { name: 'Actualizar empresas y permisos' }))
    expect(await screen.findByText('Read-only documents fixture')).toBeVisible()
    await act(async () => read.resolve('Stale requests fixture'))
    expect(screen.queryByText('Stale requests fixture')).not.toBeInTheDocument()
    expect(load.mock.calls.find(([permissions]) => permissions.includes('requests.read'))?.[1].aborted).toBe(true)
  })
})

it('invalidates an active scope when a protected provider reports authorization failure', async () => {
  vi.spyOn(globalThis, 'fetch').mockImplementation((url) => {
    const suffix = path(url)
    if (suffix === '') return Promise.resolve(json(members))
    if (suffix.endsWith('/context')) return Promise.resolve(json({ organizationId: north }))
    return Promise.resolve(json([{ code: 'requests.read' }]))
  })
  function ProtectedFixture() {
    useOrganizationQuery(['protected'], async () => { return organizationFailure('http', 403, 'ORGANIZATION_FORBIDDEN') })
    return <p>Scoped content</p>
  }
  fixture(<ProtectedFixture />)
  await select(north)
  expect(await screen.findByText('No tienes permiso para esta acción en la empresa.')).toBeVisible()
  expect(screen.queryByText('Scoped content')).not.toBeInTheDocument()
  expect(screen.getByLabelText('Empresa')).toHaveValue('')
})

it('does not expose late provider errors from a revoked scope', async () => {
  const controller = new AbortController()
  const scope: OrganizationScope = {
    organizationId: parseOrganizationId(north)!, userId: 1, sessionEpoch: 1, revision: 1,
    permissions: ['requests.read'], signal: controller.signal,
    isCurrent: () => !controller.signal.aborted,
    assertCurrent: () => controller.signal.throwIfAborted(),
    invalidateAccess: () => controller.abort(),
  }
  const late = Promise.withResolvers<string>()
  const operation = runInOrganization(scope, () => late.promise)
  controller.abort()
  late.reject(new Error('Private old-context error'))
  await expect(operation).rejects.toMatchObject({ name: 'AbortError' })
})

it('an active membership with no grants verifies context but grants nothing', async () => {
  vi.spyOn(globalThis, 'fetch').mockImplementation((url) => {
    const suffix = path(url)
    if (suffix === '') return Promise.resolve(json(members))
    if (suffix.endsWith('/context')) return Promise.resolve(json({ organizationId: north }))
    return Promise.resolve(json([]))
  })
  fixture()
  await select(north)
  expect(await screen.findByText('No tienes permisos asignados en esta empresa.')).toBeVisible()
  expect(screen.getByText('Contexto de empresa verificado')).toBeVisible()
  expect(screen.queryByText('requests.read')).not.toBeInTheDocument()
})

it('returns a typed business denial instead of rejecting an expected HTTP 403', async () => {
  vi.spyOn(globalThis, 'fetch').mockResolvedValue(json({ code: 'ORGANIZATION_FORBIDDEN' }, 403))
  const result = await organizationsApi.resolve(parseOrganizationId(north)!, useAuthStore.getState().sessionEpoch, new AbortController().signal)
  expect(result).toEqual({ ok: false, error: { kind: 'http', status: 403, code: 'ORGANIZATION_FORBIDDEN' } })
})
