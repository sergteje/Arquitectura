import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { StrictMode } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { SessionQueryProvider } from '@/components/SessionQueryProvider'
import { OrganizationNavigationHarness } from './organizationNavigationTestHarness'
import { organizationAdministrationApi, parseUserIdText } from '@/services/organizationAdministrationApi'
import { organizationsApi, parseOrganizationId } from '@/services/organizationsApi'
import { setUiLocale, t } from '@/lib/uiText'
import { useAuthStore } from '@/stores/authStore'

const north = '9007199254740993'
const south = '9007199254740994'
const role = '9223372036854775807'
const marker = 'a'.repeat(64) // synthetic test-only marker, never a live invitation
const expiry = '2027-01-01T10:00:00Z'
const memberships = [{ organizationId: north, name: 'North' }, { organizationId: south, name: 'South' }]
const permissions = ['organizations.members.manage', 'organizations.roles.manage', 'requests.read', 'requests.read.own', 'requests.notes.read', 'requests.customFields.manage', 'future.read']
function login(id = 1) {
  useAuthStore.getState().login({ user: { id, email: 'fixture@example.invalid', firstName: 'Fixture', lastName: 'User' },
    accessToken: 'access-' + id, refreshToken: 'refresh-' + id, expiresAt: new Date(Date.now() + 3600000).toISOString() })
}
function json(value: unknown, status = 200) { return new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } }) }
function path(url: RequestInfo | URL) { return String(url).split('/api/organizations')[1] }
function renderWorkspace() { return render(<StrictMode><SessionQueryProvider><OrganizationNavigationHarness administration /></SessionQueryProvider></StrictMode>) }
async function select(id: string) {
  await screen.findByRole('option', { name: id === north ? 'North' : 'South' })
  fireEvent.change(screen.getByLabelText('Empresa'), { target: { value: id } })
  await screen.findByText('Identificador: ' + id)
}
async function fillInvitationTarget() {
  const input = await screen.findByLabelText('ID de usuario destinatario')
  await waitFor(() => expect(input).not.toBeDisabled())
  fireEvent.change(input, { target: { value: '2' } })
}
function adminResponse(suffix: string) {
  if (suffix === '') return json(memberships)
  if (suffix.endsWith('/context')) return json({ organizationId: suffix.split('/')[1] })
  if (suffix.endsWith('/permissions')) return json(permissions.map(code => ({ code })))
  if (suffix.endsWith('/roles')) return json([{ roleId: role, name: 'Reader', permissions: [{ code: 'requests.read' }] }])
  if (suffix.endsWith('/members')) return json([{ userId: 1, isActive: true, roles: [{ roleId: role }] }])
  if (suffix.endsWith('/invitations')) return json([])
  return json({ code: 'ORGANIZATION_NOT_FOUND' }, 404)
}

beforeEach(() => { setUiLocale('es-ES'); login() })
afterEach(() => { cleanup(); vi.restoreAllMocks(); useAuthStore.getState().logout(); setUiLocale('es-ES') })

describe('organization invitation and administration', () => {
  it('accepts for a signed recipient without a selected scope and refreshes without automatic selection', async () => {
    let list: unknown[] = []
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation(async (url, init) => {
      if (path(url) === '') return json(list)
      if (path(url) === '/' + north + '/invitations/accept') {
        expect(init?.method).toBe('POST')
        expect(typeof init?.body === 'string' && JSON.parse(init.body).token === marker).toBe(true)
        expect(String(url).includes(marker)).toBe(false)
        expect(init?.cache).toBe('no-store')
        list = [memberships[0]]
        return json({ organizationId: north })
      }
      return json({}, 404)
    })
    renderWorkspace()
    await screen.findByText('No tienes pertenencias activas a ninguna empresa.')
    fireEvent.click(screen.getByRole('button', { name: 'Aceptar invitación', exact: true }))
    fireEvent.change(screen.getByLabelText('ID de empresa'), { target: { value: north } })
    const secretInput = screen.getByLabelText('Token de invitación recibido')
    expect(secretInput).toHaveAttribute('type', 'password')
    fireEvent.change(secretInput, { target: { value: marker } })
    expect(secretInput instanceof HTMLInputElement && secretInput.value === marker && !secretInput.hasAttribute('value')).toBe(true)
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar invitación' }))
    await screen.findByText('Invitación aceptada. Selecciona la empresa para continuar.')
    await screen.findByRole('option', { name: 'North' })
    expect(screen.getByLabelText('Empresa')).toHaveValue('')
    expect(screen.getByLabelText('Token de invitación recibido')).toHaveValue('')
    expect(fetch.mock.calls.some(([url]) => path(url).endsWith('/context'))).toBe(false)
  })

  it('does not open administration or fetch protected lists for a user without management grants', async () => {
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation(async url => {
      const suffix = path(url)
      if (suffix.endsWith('/permissions')) return json([{ code: 'requests.read' }])
      return adminResponse(suffix)
    })
    renderWorkspace()
    await select(north)
    expect(screen.queryByRole('button', { name: 'Administrar empresa' })).not.toBeInTheDocument()
    expect(fetch.mock.calls.some(([url]) => /\/(roles|members|invitations)$/.test(path(url)))).toBe(false)
  })

  it('decodes independent own and Notes grants directly, never inferring broad read', async () => {
    const id = parseOrganizationId(north)!
    const epoch = useAuthStore.getState().sessionEpoch
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(json({ organizationId: north }))
      .mockResolvedValueOnce(json([{ code: 'requests.read.own' }, { code: 'requests.notes.read' }, { code: 'future.read' }]))
    const decoded = await organizationsApi.resolve(id, epoch, new AbortController().signal)
    expect(decoded).toEqual({ ok: true, value: { organizationId: north, permissions: ['future.read', 'requests.notes.read', 'requests.read.own'] } })
  })

  it('explains broad, own and Notes independently and sends only selected raw codes', async () => {
    let written:unknown
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (url, init) => {
      const suffix = path(url)
      if (suffix.endsWith('/roles') && init?.method === 'POST') { written = JSON.parse(String(init.body)); return json({ roleId: role }, 201) }
      return adminResponse(suffix)
    })
    renderWorkspace()
    await select(north)
    fireEvent.click(screen.getByRole('button', { name: 'Administrar empresa' }))
    const roles = await screen.findByRole('region', { name: 'Roles de empresa' })
    expect(within(roles).getByRole('checkbox', { name: 'requests.read', exact: true })).toHaveAccessibleDescription('Consultar todas las solicitudes de la empresa')
    const own = within(roles).getByRole('checkbox', { name: 'requests.read.own', exact: true })
    const notes = within(roles).getByRole('checkbox', { name: 'requests.notes.read', exact: true })
    expect(own).toHaveAccessibleDescription('Consultar solo las solicitudes propias')
    expect(notes).toHaveAccessibleDescription('Consultar notas de las solicitudes permitidas')
    const custom = within(roles).getByRole('checkbox', { name: 'requests.customFields.manage', exact: true })
    expect(custom).toHaveAccessibleDescription('Administrar la configuración de campos personalizados')
    expect(custom).not.toBeChecked()
    fireEvent.change(within(roles).getByLabelText('Nombre del rol'), { target: { value: 'Own request notes' } })
    fireEvent.click(own)
    fireEvent.click(notes)
    expect(within(roles).getByRole('checkbox', { name: 'requests.read', exact: true })).not.toBeChecked()
    fireEvent.click(within(roles).getByRole('button', { name: 'Crear rol' }))
    await waitFor(() => expect(written).toEqual({ name: 'Own request notes', permissionCodes: ['requests.read.own', 'requests.notes.read'] }))
    act(() => setUiLocale('en-US'))
    await waitFor(() => expect(screen.getByRole('checkbox', { name: 'requests.read.own', exact: true })).toHaveAccessibleDescription('Read only own requests'))
    await waitFor(() => expect(screen.getByRole('checkbox', { name: 'requests.customFields.manage', exact: true })).toHaveAccessibleDescription('Manage custom field configuration'))
  })

  it('uses the actor effective permission codes dynamically and preserves typed business failures', async () => {
    let roleWritten = false
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation(async (url, init) => {
      const suffix = path(url)
      if (suffix.endsWith('/roles') && init?.method === 'POST') {
        roleWritten = true
        const body = JSON.parse(String(init.body))
        expect(body.permissionCodes).toEqual(['future.read'])
        return json({ roleId: role }, 201)
      }
      if (suffix.endsWith('/members/1') && init?.method === 'PUT')
        return json({ code: 'ORGANIZATION_LAST_ADMIN' }, 409)
      return adminResponse(suffix)
    })
    renderWorkspace()
    await select(north)
    fireEvent.click(screen.getByRole('button', { name: 'Administrar empresa' }))
    const roles = await screen.findByRole('region', { name: 'Roles de empresa' })
    fireEvent.change(within(roles).getByLabelText('Nombre del rol'), { target: { value: 'Dynamic' } })
    fireEvent.click(within(roles).getByRole('checkbox', { name: 'future.read' }))
    fireEvent.click(within(roles).getByRole('button', { name: 'Crear rol' }))
    await waitFor(() => expect(roleWritten).toBe(true))
    const members = await screen.findByRole('region', { name: 'Miembros de empresa' })
    const editMember = await within(members).findByRole('button', { name: 'Editar miembro 1' })
    await waitFor(() => expect(editMember).not.toBeDisabled())
    fireEvent.click(editMember)
    fireEvent.click(within(members).getByLabelText('Pertenencia activa'))
    fireEvent.click(within(members).getByRole('button', { name: 'Guardar pertenencia' }))
    await screen.findByText('La organización debe conservar un administrador activo.')
    expect(screen.getByLabelText('Empresa')).toHaveValue(north)
    expect(fetch.mock.calls.some(([url, init]) => path(url).endsWith('/members/1') && init?.method === 'PUT')).toBe(true)
  })

  it('keeps issued token only in a masked input property and clears it when dismissed', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (url, init) => {
      const suffix = path(url)
      if (suffix === '/' + north + '/invitations' && init?.method === 'POST')
        return json({ invitationId: role, organizationId: north, token: marker, expiresAtUtc: expiry }, 201)
      return adminResponse(suffix)
    })
    renderWorkspace()
    await select(north)
    fireEvent.click(screen.getByRole('button', { name: 'Administrar empresa' }))
    await fillInvitationTarget()
    fireEvent.click(screen.getByRole('button', { name: 'Emitir invitación' }))
    const aside = await screen.findByRole('complementary', { name: 'Token de invitación emitido' })
    const input = within(aside).getByLabelText('Token de invitación emitido', { selector: 'input' }) as HTMLInputElement
    expect(input.type === 'password' && input.value === marker && !input.hasAttribute('value')).toBe(true)
    expect(aside.outerHTML.includes(marker)).toBe(false)
    fireEvent.click(within(aside).getByRole('button', { name: 'Cerrar token' }))
    expect(input.value.length).toBe(0)
    expect(aside.isConnected).toBe(false)
  })

  it('drops late invitation secrets when leaving an organization and never stores them', async () => {
    const late = Promise.withResolvers<Response>()
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation((url, init) => {
      const suffix = path(url)
      if (suffix === '/' + north + '/invitations' && init?.method === 'POST') return late.promise
      return Promise.resolve(adminResponse(suffix))
    })
    renderWorkspace()
    await select(north)
    fireEvent.click(screen.getByRole('button', { name: 'Administrar empresa' }))
    await fillInvitationTarget()
    fireEvent.click(screen.getByRole('button', { name: 'Emitir invitación' }))
    await waitFor(() => expect(fetch.mock.calls.some(([url, init]) => path(url) === '/' + north + '/invitations' && init?.method === 'POST')).toBe(true))
    const request = fetch.mock.calls.find(([url, init]) => path(url) === '/' + north + '/invitations' && init?.method === 'POST')
    await select(south)
    await act(async () => late.resolve(json({ invitationId: role, organizationId: north, token: marker, expiresAtUtc: expiry }, 201)))
    expect(request?.[1]?.signal?.aborted).toBe(true)
    expect(screen.queryByLabelText('Token de invitación emitido')).not.toBeInTheDocument()
    expect(document.body.textContent?.includes(marker)).toBe(false)
    expect(Object.values(localStorage).some(value => String(value).includes(marker))).toBe(false)
    expect(Object.values(sessionStorage).some(value => String(value).includes(marker))).toBe(false)
  })

  it('refreshes a committed invitation after same-scope close/reopen before its late receipt, without exposing the token', async () => {
    const late = Promise.withResolvers<Response>()
    let committed = false
    let reads = 0
    let holdFreshRead = false
    const freshRead = Promise.withResolvers<Response>()
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation((url, init) => {
      const suffix = path(url)
      if (suffix === '/' + north + '/invitations') {
        if (init?.method === 'POST') return late.promise
        reads++
        if (holdFreshRead) return freshRead.promise
        return Promise.resolve(json(committed ? [{
          invitationId: role, targetUserId: 2, issuerUserId: 1, expiresAtUtc: expiry, state: 'pending', roles: [],
        }] : []))
      }
      return Promise.resolve(adminResponse(suffix))
    })
    renderWorkspace()
    await select(north)
    const toggle = screen.getByRole('button', { name: 'Administrar empresa' })
    fireEvent.click(toggle)
    await fillInvitationTarget()
    const issue = screen.getByRole('button', { name: 'Emitir invitación' })
    fireEvent.click(issue)
    fireEvent.click(issue)
    const posts = () => fetch.mock.calls.filter(([url, init]) => path(url) === '/' + north + '/invitations' && init?.method === 'POST')
    await waitFor(() => expect(posts()).toHaveLength(1))
    const request = posts()[0]
    const readsBeforeClose = reads
    fireEvent.click(toggle)
    expect(request?.[1]?.signal?.aborted).toBe(true)
    // The disposable server committed before the transport delivered the receipt.
    committed = true
    holdFreshRead = true
    fireEvent.click(toggle)
    await waitFor(() => expect(reads).toBeGreaterThan(readsBeforeClose))
    expect(await screen.findByLabelText(t('organization.adminTargetId'))).toBeDisabled()
    expect(screen.queryByRole('button', { name: t('organization.adminRevokeFor', { id: 2 }) })).not.toBeInTheDocument()
    holdFreshRead = false
    await act(async () => freshRead.resolve(json([{
      invitationId: role, targetUserId: 2, issuerUserId: 1, expiresAtUtc: expiry, state: 'pending', roles: [],
    }])))
    expect(await screen.findByRole('button', { name: t('organization.adminRevokeFor', { id: 2 }) })).toBeVisible()
    const readsAfterReopen = reads
    await act(async () => late.resolve(json({ invitationId: role, organizationId: north, token: marker, expiresAtUtc: expiry }, 201)))
    await waitFor(() => expect(reads).toBeGreaterThan(readsAfterReopen))
    expect(posts()).toHaveLength(1)
    expect(screen.queryByLabelText('Token de invitación emitido')).not.toBeInTheDocument()
    expect(screen.queryByText(t('organization.adminSaved'))).not.toBeInTheDocument()
    expect(screen.queryByText(t('organization.adminUnconfirmed'))).not.toBeInTheDocument()
    expect(document.body.textContent?.includes(marker)).toBe(false)
    expect(Object.values(sessionStorage).some(value => String(value).includes(marker))).toBe(false)
  })

  it('revalidates effective grants when a detached role edit may have committed in the same scope', async () => {
    const late = Promise.withResolvers<Response>()
    let committed = false
    let permissionReads = 0
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation((url, init) => {
      const suffix = path(url)
      if (suffix === '/' + north + '/roles/' + role && init?.method === 'PUT') return late.promise
      if (suffix === '/' + north + '/permissions') {
        permissionReads++
        return Promise.resolve(json(permissions.filter(code => !committed || code !== 'requests.read').map(code => ({ code }))))
      }
      return Promise.resolve(adminResponse(suffix))
    })
    renderWorkspace()
    await select(north)
    const toggle = screen.getByRole('button', { name: 'Administrar empresa' })
    fireEvent.click(toggle)
    const edit = await screen.findByRole('button', { name: t('organization.adminEditRole', { name: 'Reader' }) })
    fireEvent.click(edit)
    const roles = screen.getByRole('region', { name: 'Roles de empresa' })
    fireEvent.click(within(roles).getByRole('checkbox', { name: 'requests.read', exact: true }))
    fireEvent.click(within(roles).getByRole('button', { name: t('organization.adminSaveRole') }))
    const writes = () => fetch.mock.calls.filter(([url, init]) => path(url) === '/' + north + '/roles/' + role && init?.method === 'PUT')
    await waitFor(() => expect(writes()).toHaveLength(1))
    fireEvent.click(toggle)
    expect(writes()[0][1]?.signal?.aborted).toBe(true)
    const readsBeforeSettlement = permissionReads
    committed = true
    await act(async () => late.resolve(json({ roleId: role })))
    await waitFor(() => expect(permissionReads).toBeGreaterThan(readsBeforeSettlement))
    await waitFor(() => {
      const summary = screen.getByRole('region', { name: t('organization.verified') })
      expect(within(summary).queryByText('requests.read', { exact: true })).not.toBeInTheDocument()
    })
    expect(writes()).toHaveLength(1)
    expect(screen.queryByText(t('organization.adminSaved'))).not.toBeInTheDocument()
    expect(screen.queryByText(t('organization.adminUnconfirmed'))).not.toBeInTheDocument()
  })

  it('does not revalidate another scope after a detached membership edit settles', async () => {
    const late = Promise.withResolvers<Response>()
    const reads = new Map<string, number>()
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation((url, init) => {
      const suffix = path(url)
      if (suffix === '/' + north + '/members/1' && init?.method === 'PUT') return late.promise
      if (suffix.endsWith('/permissions')) reads.set(suffix, (reads.get(suffix) ?? 0) + 1)
      return Promise.resolve(adminResponse(suffix))
    })
    renderWorkspace()
    await select(north)
    fireEvent.click(screen.getByRole('button', { name: 'Administrar empresa' }))
    const edit = await screen.findByRole('button', { name: 'Editar miembro 1' })
    await waitFor(() => expect(edit).not.toBeDisabled())
    fireEvent.click(edit)
    const members = screen.getByRole('region', { name: 'Miembros de empresa' })
    fireEvent.click(within(members).getByLabelText('Pertenencia activa'))
    fireEvent.click(within(members).getByRole('button', { name: 'Guardar pertenencia' }))
    const writes = () => fetch.mock.calls.filter(([url, init]) => path(url) === '/' + north + '/members/1' && init?.method === 'PUT')
    await waitFor(() => expect(writes()).toHaveLength(1))
    await select(south)
    expect(writes()[0][1]?.signal?.aborted).toBe(true)
    const northBefore = reads.get('/' + north + '/permissions')
    const southBefore = reads.get('/' + south + '/permissions')
    await act(async () => late.resolve(new Response(null, { status: 204 })))
    expect(reads.get('/' + north + '/permissions')).toBe(northBefore)
    expect(reads.get('/' + south + '/permissions')).toBe(southBefore)
    expect(writes()).toHaveLength(1)
    expect(screen.getByLabelText('Empresa')).toHaveValue(south)
    expect(screen.queryByText(t('organization.adminSaved'))).not.toBeInTheDocument()
    expect(screen.queryByText(t('organization.adminUnconfirmed'))).not.toBeInTheDocument()
  })

  it('accepts explicit empty role and permission arrays but rejects missing or null arrays', async () => {
    const id = parseOrganizationId(north)!
    const epoch = useAuthStore.getState().sessionEpoch
    const signal = new AbortController().signal
    const fetch = vi.spyOn(globalThis, 'fetch')
    fetch.mockResolvedValueOnce(json([{ userId: 2, isActive: false, roles: [] }]))
    expect(await organizationAdministrationApi.members(id, epoch, signal)).toEqual({ ok: true, value: [{ userId: 2, isActive: false, roleIds: [] }] })
    fetch.mockResolvedValueOnce(json([{ roleId: role, name: 'Empty', permissions: [] }]))
    expect(await organizationAdministrationApi.roles(id, epoch, signal)).toEqual({ ok: true, value: [{ roleId: role, name: 'Empty', permissions: [] }] })
    const invitation = { invitationId: role, targetUserId: 2, issuerUserId: 1, expiresAtUtc: expiry, state: 'pending' }
    fetch.mockResolvedValueOnce(json([{ ...invitation, roles: [] }]))
    expect(await organizationAdministrationApi.invitations(id, epoch, signal)).toEqual({ ok: true, value: [{ ...invitation, roleIds: [] }] })
    fetch.mockResolvedValueOnce(json([{ userId: 2, isActive: false, roles: null }]))
    expect((await organizationAdministrationApi.members(id, epoch, signal)).ok).toBe(false)
    fetch.mockResolvedValueOnce(json([{ roleId: role, name: 'Empty' }]))
    expect((await organizationAdministrationApi.roles(id, epoch, signal)).ok).toBe(false)
    fetch.mockResolvedValueOnce(json([{ ...invitation, roles: null }]))
    expect((await organizationAdministrationApi.invitations(id, epoch, signal)).ok).toBe(false)
  })

  it('rejects malformed BIGINT/token/user responses and returns expected failures as data', async () => {
    const id = parseOrganizationId(north)!
    const epoch = useAuthStore.getState().sessionEpoch
    const signal = new AbortController().signal
    const fetch = vi.spyOn(globalThis, 'fetch').mockResolvedValue(json([{ roleId: Number(role), name: 'Reader', permissions: [] }]))
    expect((await organizationAdministrationApi.roles(id, epoch, signal)).ok).toBe(false)
    const calls = fetch.mock.calls.length
    expect((await organizationAdministrationApi.accept(id, epoch, signal, 'invalid')).ok).toBe(false)
    expect(fetch.mock.calls).toHaveLength(calls)
    for (const invalid of ['0', '01', '-1', '+1', '2147483648']) expect(parseUserIdText(invalid)).toBeNull()
    expect(parseUserIdText('2147483647')).toBe(2147483647)
  })
})
