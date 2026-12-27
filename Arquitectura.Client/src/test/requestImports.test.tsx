import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { OrganizationScopeContext, organizationQueryKey, type OrganizationScope } from '@/components/organizations/organizationScope'
import { ImportRequestsPanel } from '@/components/requests/ImportRequestsPanel'
import { requestImportsApi, MAX_IMPORT_BYTES, type ImportDocument, type ImportPreview } from '@/services/requestImportsApi'
import { organizationFailure, organizationSuccess, parseOrganizationId } from '@/services/organizationsApi'
import { setUiLocale } from '@/lib/uiText'
import { useAuthStore, isCurrentSession } from '@/stores/authStore'

const id = '94d2ac61-c7de-4e16-a4cf-80110c414e50'
const orgId = parseOrganizationId('9007199254740993')!
const grants = ['documents.read', 'documents.write', 'requests.read', 'requests.write', 'requests.notes.read']
const source: ImportDocument = {
  id, fileName: 'requests fixture.csv', contentType: 'text/csv', sizeBytes: 60,
  expiresAt: '2027-01-01T10:00:00Z',
}
const preview: ImportPreview = {
  previewId: id, sha256Hex: 'a'.repeat(64), expiresAt: source.expiresAt,
  rows: [{
    rowNumber: 2, worksheet: null, subject: 'Literal =SUM(A1)', notes: 'Texto original',
    line: '<img src=x onerror=alert(1)>',
    issues: [{ code: 'IMPORT_FORMULA_LIKE_LITERAL', field: 'subject', severity: 'warning' }],
  }],
  canCommit: true, committedCount: null, committedAt: null,
}
const receipt = { previewId: id, requestCount: 1, committedAt: '2026-12-26T08:00:00Z' }
function scopeFixture(permissions = grants) {
  const controller = new AbortController()
  const epoch = useAuthStore.getState().sessionEpoch
  const scope: OrganizationScope = {
    organizationId: orgId, userId: 7, sessionEpoch: epoch, revision: 1, permissions,
    signal: controller.signal,
    isCurrent: () => !controller.signal.aborted && isCurrentSession(epoch),
    assertCurrent: () => { if (!scope.isCurrent()) throw new DOMException('Scope changed', 'AbortError') },
    invalidateAccess: vi.fn(() => controller.abort()),
  }
  return { scope, controller }
}

function json(value: unknown, status = 200) {
  return new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
}

beforeEach(() => {
  useAuthStore.getState().login({
    user: { id: 7, email: 'fixture@example.invalid', firstName: 'Fixture', lastName: 'User' },
    accessToken: 'access-fixture', refreshToken: 'refresh-fixture',
    expiresAt: new Date(Date.now() + 3600000).toISOString(),
  })
})
afterEach(() => { cleanup(); vi.restoreAllMocks(); useAuthStore.getState().logout(); setUiLocale('es-ES') })

describe('import API Result boundary', () => {
  it('uploads raw private file and posts only immutable server IDs for preview and commit', async () => {
    const { scope } = scopeFixture()
    const file = new File(['Subject,Notes,Line\nTest,Note,Line'], 'requests fixture.csv', { type: 'text/csv' })
    const fetch = vi.spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(json(source, 201)).mockResolvedValueOnce(json(preview)).mockResolvedValueOnce(json(receipt))
    const signal = new AbortController().signal
    expect(await requestImportsApi.upload(scope, file, signal)).toEqual(organizationSuccess(source))
    expect(await requestImportsApi.preview(scope, id, signal)).toEqual(organizationSuccess(preview))
    expect(await requestImportsApi.commit(scope, id, signal)).toEqual(organizationSuccess(receipt))
    const [url, init] = fetch.mock.calls[0]
    expect(String(url)).toContain('/api/documents/' + orgId + '?fileName=requests%20fixture.csv')
    expect(init?.body).toBe(file)
    expect(new Headers(init?.headers).get('Content-Type')).toBe('text/csv')
    expect(new Headers(init?.headers).get('Authorization')).toBe('Bearer access-fixture')
    expect(fetch.mock.calls[1][0]).toContain('/api/organizations/' + orgId + '/lab-requests/imports/' + id + '/preview')
    expect(fetch.mock.calls[2][0]).toContain('/api/organizations/' + orgId + '/lab-requests/imports/' + id + '/commit')
    expect(fetch.mock.calls.slice(1).every(([, options]) => options?.method === 'POST' && options.body === undefined)).toBe(true)
  })

  it('rejects invalid file/ID and contradictory or mismatched preview as Result failures', async () => {
    const { scope } = scopeFixture()
    const fetch = vi.spyOn(globalThis, 'fetch')
    const signal = new AbortController().signal
    expect((await requestImportsApi.upload(scope, new File(['x'], 'bad.exe'), signal)).ok).toBe(false)
    expect((await requestImportsApi.upload(scope, new File([new Uint8Array(MAX_IMPORT_BYTES + 1)], 'big.csv'), signal)).ok).toBe(false)
    expect((await requestImportsApi.commit(scope, '../../bad', signal)).ok).toBe(false)
    expect(fetch).not.toHaveBeenCalled()
    fetch.mockResolvedValueOnce(json({ ...preview, previewId: '00000000-0000-0000-0000-000000000001' }))
    expect(await requestImportsApi.preview(scope, id, signal)).toEqual(organizationFailure('invalidResponse'))
    fetch.mockResolvedValueOnce(json({ ...preview, rows: [{ ...preview.rows[0], issues: [{ code: 'IMPORT_TEXT_REQUIRED', field: 'subject', severity: 'error' }] }] }))
    expect(await requestImportsApi.preview(scope, id, signal)).toEqual(organizationFailure('invalidResponse'))
  })

  it('returns expected HTTP denials and invalidates the lease; does not throw business errors', async () => {
    const { scope } = scopeFixture()
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(json({ code: 'ORGANIZATION_FORBIDDEN' }, 403))
    const result = await requestImportsApi.preview(scope, id, new AbortController().signal)
    expect(result).toEqual(organizationFailure('http', 403, 'ORGANIZATION_FORBIDDEN'))
    expect(scope.invalidateAccess).toHaveBeenCalledWith({ kind: 'http', status: 403, code: 'ORGANIZATION_FORBIDDEN' })
  })

  it('aborts and rejects a late response from an old lease', async () => {
    const { scope, controller } = scopeFixture()
    const deferred = Promise.withResolvers<Response>()
    const fetch = vi.spyOn(globalThis, 'fetch').mockReturnValue(deferred.promise)
    const result = requestImportsApi.preview(scope, id, new AbortController().signal)
    await waitFor(() => expect(fetch).toHaveBeenCalled())
    controller.abort()
    deferred.resolve(json(preview))
    await expect(result).rejects.toMatchObject({ name: 'AbortError' })
    expect(fetch.mock.calls[0][1]?.signal?.aborted).toBe(true)
  })
})

function renderPanel(permissions = grants) {
  const { scope } = scopeFixture(permissions)
  const client = new QueryClient()
  const view = render(<OrganizationScopeContext.Provider value={scope}>
    <QueryClientProvider client={client}><ImportRequestsPanel /></QueryClientProvider>
  </OrganizationScopeContext.Provider>)
  return { ...view, scope, client }
}

async function startPreview(container: HTMLElement) {
  const input = container.querySelector<HTMLInputElement>('input[type=file]')!
  fireEvent.change(input, { target: { files: [new File(['Subject,Notes,Line\nFixture,Text,Line'], 'fixture.csv')] } })
  await act(async () => { fireEvent.click(screen.getByRole('button', { name: 'Cargar y obtener vista previa' })) })
}

async function confirmImport() {
  fireEvent.click(screen.getByRole('button', { name: 'Confirmar importación', exact: true }))
  const dialog = await screen.findByRole('alertdialog')
  await act(async () => { fireEvent.click(within(dialog).getByRole('button', { name: 'Confirmar importación' })) })
}

function expectStep(label: string, name = 'Etapas de importación') {
  const steps = screen.getByRole('list', { name })
  const active = steps.querySelectorAll('[aria-current="step"]')
  expect(active).toHaveLength(1)
  expect(active[0]).toHaveTextContent(label)
}

describe('import review and explicit commit workflow', () => {
  it('does not expose import controls without the full required permission set', () => {
    const upload = vi.spyOn(requestImportsApi, 'upload')
    renderPanel(['documents.write', 'requests.read'])
    expect(screen.queryByRole('heading', { name: 'Importar solicitudes de prueba' })).not.toBeInTheDocument()
    expect(upload).not.toHaveBeenCalled()
  })

  it('reviews literal data, relocalizes warnings, and commits only after confirmation', async () => {
    const { container, client, scope } = renderPanel()
    expectStep('Archivo')
    const upload = vi.spyOn(requestImportsApi, 'upload').mockResolvedValue(organizationSuccess(source))
    vi.spyOn(requestImportsApi, 'preview').mockResolvedValue(organizationSuccess(preview))
    const commit = vi.spyOn(requestImportsApi, 'commit').mockResolvedValue(organizationSuccess(receipt))
    const scopedKey = organizationQueryKey(scope, ['lab-requests'])
    client.setQueryData(scopedKey, ['old scoped row'])
    client.setQueryData(['grids', 'WeatherForecasts', 'data'], ['global'])
    await startPreview(container)
    expect(await screen.findByText('Literal =SUM(A1)')).toBeVisible()
    expectStep('Revisión')
    expect(screen.getByRole('region', { name: 'Vista previa de importación' })).toHaveAttribute('tabindex', '0')
    expect(screen.getByText('<img src=x onerror=alert(1)>')).toBeVisible()
    expect(screen.queryByRole('img')).not.toBeInTheDocument()
    expect(screen.getByText('Texto con aspecto de fórmula; se conserva como texto literal.')).toBeVisible()
    act(() => setUiLocale('en-US'))
    expectStep('Review', 'Import stages')
    expect(screen.getByText('Formula-like text is retained as literal text.')).toBeVisible()
    expect(screen.getByText('Texto original')).toBeVisible()
    act(() => setUiLocale('es-ES'))
    expect(commit).not.toHaveBeenCalled()
    await confirmImport()
    expect(await screen.findByText('Solicitudes creadas: 1')).toBeVisible()
    expectStep('Recibo')
    expect(upload).toHaveBeenCalledTimes(1)
    expect(commit).toHaveBeenCalledWith(scope, id, expect.any(AbortSignal))
    expect(client.getQueryState(scopedKey)?.isInvalidated).toBe(true)
    expect(client.getQueryState(['grids', 'WeatherForecasts', 'data'])?.isInvalidated).toBe(false)
  })

  it('blocks commit on an invalid server preview', async () => {
    const { container } = renderPanel()
    vi.spyOn(requestImportsApi, 'upload').mockResolvedValue(organizationSuccess(source))
    vi.spyOn(requestImportsApi, 'preview').mockResolvedValue(organizationSuccess({
      ...preview, canCommit: false, rows: [{ ...preview.rows[0], issues: [{ code: 'IMPORT_TEXT_REQUIRED', field: 'subject', severity: 'error' }] }],
    }))
    const commit = vi.spyOn(requestImportsApi, 'commit')
    await startPreview(container)
    expect(await screen.findByText('El texto es obligatorio.')).toBeVisible()
    expectStep('Revisión')
    expect(screen.getByRole('button', { name: 'Confirmar importación' })).toBeDisabled()
    expect(commit).not.toHaveBeenCalled()
  })

  it('cancels preview and ignores late result even when transport ignores abort', async () => {
    const { container } = renderPanel()
    vi.spyOn(requestImportsApi, 'upload').mockResolvedValue(organizationSuccess(source))
    const pending = Promise.withResolvers<ReturnType<typeof organizationSuccess<ImportPreview>>>()
    const load = vi.spyOn(requestImportsApi, 'preview').mockReturnValue(pending.promise)
    await startPreview(container)
    await waitFor(() => expect(load).toHaveBeenCalled())
    fireEvent.click(screen.getByRole('button', { name: 'Cancelar operación' }))
    expect(load.mock.calls[0][2].aborted).toBe(true)
    await act(async () => pending.resolve(organizationSuccess(preview)))
    expect(screen.queryByText('Literal =SUM(A1)')).not.toBeInTheDocument()
    expect(screen.getByText(/Operación cancelada/)).toBeVisible()
    expectStep('Archivo')
  })

  it('retries an uncertain commit only with the same preview ID, never a new upload', async () => {
    const { container, scope } = renderPanel()
    const upload = vi.spyOn(requestImportsApi, 'upload').mockResolvedValue(organizationSuccess(source))
    vi.spyOn(requestImportsApi, 'preview').mockResolvedValue(organizationSuccess(preview))
    const commit = vi.spyOn(requestImportsApi, 'commit').mockRejectedValueOnce(new Error('Network failed'))
      .mockResolvedValueOnce(organizationSuccess(receipt))
    await startPreview(container)
    await screen.findByText('Literal =SUM(A1)')
    await confirmImport()
    expect(await screen.findByText(/No se pudo confirmar el resultado/)).toBeVisible()
    expectStep('Confirmación')
    expect(screen.queryByRole('button', { name: 'Seleccionar archivo' })).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Reintentar confirmación de la misma vista previa' }))
    const retryDialog = await screen.findByRole('alertdialog')
    await act(async () => { fireEvent.click(within(retryDialog).getByRole('button', { name: 'Confirmar importación' })) })
    expect(await screen.findByText('Solicitudes creadas: 1')).toBeVisible()
    expect(commit).toHaveBeenCalledTimes(2)
    expect(commit.mock.calls.map(([lease, previewId]) => [lease, previewId])).toEqual([[scope, id], [scope, id]])
    expect(upload).toHaveBeenCalledTimes(1)
  })
})

it('does not expose a second commit, upload or cancellation while a submitted write is pending', async () => {
  const { container } = renderPanel()
  vi.spyOn(requestImportsApi, 'upload').mockResolvedValue(organizationSuccess(source))
  vi.spyOn(requestImportsApi, 'preview').mockResolvedValue(organizationSuccess(preview))
  const pending = Promise.withResolvers<ReturnType<typeof organizationSuccess<typeof receipt>>>()
  const commit = vi.spyOn(requestImportsApi, 'commit').mockReturnValue(pending.promise)
  await startPreview(container)
  await screen.findByText('Literal =SUM(A1)')
  await confirmImport()
  expect(await screen.findByText(/Confirmando la importación/)).toBeVisible()
  expectStep('Confirmación')
  expect(screen.queryByRole('button', { name: 'Confirmar importación', exact: true })).not.toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Seleccionar otro archivo' })).not.toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Cancelar operación' })).not.toBeInTheDocument()
  expect(commit).toHaveBeenCalledTimes(1)
  await act(async () => pending.resolve(organizationSuccess(receipt)))
  expect(await screen.findByText('Solicitudes creadas: 1')).toBeVisible()
})
