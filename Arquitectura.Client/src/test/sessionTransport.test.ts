import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { DataTableRestAdapter } from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import { organizationFailure, requestSessionBlob, requestSessionResult } from '@/services/organizationsApi'
import { useAuthStore } from '@/stores/authStore'

function login() {
  useAuthStore.getState().login({
    user: { id: 7, email: 'fixture@example.invalid', firstName: 'Fixture', lastName: 'User' },
    accessToken: 'access-fixture', refreshToken: 'refresh-fixture',
    expiresAt: new Date(Date.now() + 3600000).toISOString(),
  })
  return useAuthStore.getState().sessionEpoch
}

const path = '/api/organizations/9007199254740993/context'
const signal = () => new AbortController().signal
const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), {
  status, headers: { 'Content-Type': 'application/problem+json' },
})
const grid = () => new DataTableRestAdapter({ baseUrl: 'https://api.example.invalid/', getAccessToken: () => 'injected' })

let epoch: number
beforeEach(() => { epoch = login() })
afterEach(() => { vi.restoreAllMocks(); useAuthStore.getState().logout() })

describe('shared session transport boundaries', () => {
  it('preserves required session authorization, no-store and the original signal', async () => {
    const fetch = vi.spyOn(globalThis, 'fetch').mockResolvedValue(json({ organizationId: '9007199254740993' }))
    const controller = new AbortController()
    expect(await requestSessionResult(path, epoch, controller.signal, { headers: { Authorization: 'stale' } })).toEqual({ ok: true, value: { organizationId: '9007199254740993' } })
    const [url, init] = fetch.mock.calls[0]
    expect(String(url)).toContain(path)
    expect(init).toMatchObject({ cache: 'no-store', signal: controller.signal })
    expect(new Headers(init?.headers).get('Authorization')).toBe('Bearer access-fixture')
    for (const route of ['/api/../private', '/api/%2e%2e/private', '/api/./private', '/api/\\private', 'https://outside.invalid/api/private']) {
      expect(await requestSessionResult(route, epoch, controller.signal)).toEqual(organizationFailure('invalidRequest'))
    }
    expect(fetch).toHaveBeenCalledTimes(1)
  })

  it('does not request a private route without credentials but preserves optional grid injection and encoded path', async () => {
    const fetch = vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(new Response(null, { status: 204 })).mockResolvedValueOnce(json([]))
    useAuthStore.getState().logout()
    expect(await requestSessionResult(path, useAuthStore.getState().sessionEpoch, signal())).toEqual(organizationFailure('http', 401, 'AUTH_REQUIRED'))
    expect(fetch).not.toHaveBeenCalled()
    await expect(grid().resetPreferences('table / key')).resolves.toBeUndefined()
    expect(fetch.mock.calls[0][0]).toBe('https://api.example.invalid/api/datatable/table%20%2F%20key/preferences')
    expect(new Headers(fetch.mock.calls[0][1]?.headers).get('Authorization')).toBe('Bearer injected')
    expect(fetch.mock.calls[0][1]?.cache).toBeUndefined()
    await new DataTableRestAdapter({ baseUrl: 'https://api.example.invalid', getAccessToken: () => null }).listDefinitions()
    expect(new Headers(fetch.mock.calls[1][1]?.headers).has('Authorization')).toBe(false)
  })

  it('decodes an HTTP problem once for either Result or the grid compatibility error', async () => {
    const details = { status: 409, code: 'PREFERENCES_CONFLICT', detail: 'revision changed', errors: { revision: ['2'] }, instance: '/test' }
    const fetch = vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(json(details, 409)).mockResolvedValueOnce(json(details, 409))
    expect(await requestSessionResult(path, epoch, signal())).toEqual(organizationFailure('http', 409, 'PREFERENCES_CONFLICT'))
    await expect(grid().downloadExport('req')).rejects.toMatchObject({ name: 'GridApiError', status: 409, code: 'PREFERENCES_CONFLICT', errors: details.errors, problem: details })
    const malformed = { code: ['not a stable code'], status: '404', detail: 4, errors: { revision: '2' } }
    fetch.mockResolvedValueOnce(json(malformed, 403)).mockResolvedValueOnce(json(malformed, 403))
    expect(await requestSessionResult(path, epoch, signal())).toEqual(organizationFailure('http', 403))
    await expect(grid().getDefinition('table')).rejects.toMatchObject({ name: 'GridApiError', status: 403, code: null, errors: null, problem: {} })
    fetch.mockResolvedValueOnce(json(['not a problem'], 500)).mockResolvedValueOnce(new Response('not json', { status: 500 }))
    expect(await requestSessionResult(path, epoch, signal())).toEqual(organizationFailure('http', 500))
    await expect(grid().downloadExport('req')).rejects.toMatchObject({ status: 500, code: null, problem: null })
    // The existing Result client tolerates a legacy untyped JSON error, whereas
    // the grid consumes problem documents only when advertised as JSON.
    fetch.mockResolvedValueOnce(new Response(JSON.stringify(details), { status: 409 }))
      .mockResolvedValueOnce(new Response(JSON.stringify(details), { status: 409 }))
    expect(await requestSessionResult(path, epoch, signal())).toEqual(organizationFailure('http', 409, 'PREFERENCES_CONFLICT'))
    await expect(grid().getDefinition('table')).rejects.toMatchObject({ status: 409, code: null, problem: null })
  })

  it('preserves 204, invalid JSON and strict binary content types on the Result boundary', async () => {
    const fetch = vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(new Response(null, { status: 204 })).mockResolvedValueOnce(new Response('broken json'))
      .mockResolvedValueOnce(new Response('not pdf', { headers: { 'Content-Type': 'text/html' } }))
      .mockResolvedValueOnce(new Response('', { headers: { 'Content-Type': 'application/pdf' } }))
      .mockResolvedValueOnce(new Response('%PDF-test', { headers: { 'Content-Type': 'application/pdf; charset=binary' } }))
    expect(await requestSessionResult(path, epoch, signal())).toEqual({ ok: true, value: null })
    expect(await requestSessionResult(path, epoch, signal())).toEqual(organizationFailure('invalidResponse'))
    expect(await requestSessionBlob(path, epoch, signal(), 'application/pdf')).toEqual(organizationFailure('invalidResponse'))
    expect(await requestSessionBlob(path, epoch, signal(), 'application/pdf')).toEqual(organizationFailure('invalidResponse'))
    const pdf = await requestSessionBlob(path, epoch, signal(), 'application/pdf')
    expect(pdf.ok && pdf.value.size).toBeGreaterThan(0)
    fetch.mockResolvedValueOnce(new Response(null, { status: 204 }))
    await expect(grid().resetPreferences('table')).resolves.toBeUndefined()
  })

  it.each(['204', 'wrong MIME'] as const)('rejects stale %s after the transport settles but before the public Result boundary', async kind => {
    const late = Promise.withResolvers<Response>()
    const started = Promise.withResolvers<void>()
    const controller = new AbortController()
    vi.spyOn(globalThis, 'fetch').mockImplementation(() => { started.resolve(); return late.promise })
    const operation = kind === '204' ? requestSessionResult(path, epoch, controller.signal)
      : requestSessionBlob(path, epoch, controller.signal, 'application/pdf')
    const check = expect(operation).rejects.toMatchObject({ name: 'AbortError' })
    await started.promise
    late.resolve(kind === '204' ? new Response(null, { status: 204 }) : new Response('html', { headers: { 'Content-Type': 'text/html' } }))
    // The provider completion runs first. The session/abort changes in the following
    // microtask, before the public request continuation consumes the response.
    queueMicrotask(() => kind === '204' ? login() : controller.abort())
    await check
  })

  it('does not deliver AUTH_REQUIRED from a session replaced just after token resolution', async () => {
    const fetch = vi.spyOn(globalThis, 'fetch')
    useAuthStore.getState().logout()
    const operation = requestSessionResult(path, useAuthStore.getState().sessionEpoch, signal())
    const check = expect(operation).rejects.toMatchObject({ name: 'AbortError' })
    queueMicrotask(login)
    await check
    expect(fetch).not.toHaveBeenCalled()
  })

  it('checks again after the JSON decoder completes, not only after its provider resolves', async () => {
    const late = Promise.withResolvers<unknown>()
    const started = Promise.withResolvers<void>()
    const response = json({})
    vi.spyOn(response, 'json').mockImplementation(() => { started.resolve(); return late.promise })
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(response)
    const operation = requestSessionResult(path, epoch, signal())
    const check = expect(operation).rejects.toMatchObject({ name: 'AbortError' })
    await started.promise
    late.resolve({ organizationId: '9007199254740993' })
    queueMicrotask(() => queueMicrotask(login))
    await check
  })

  it('checks the global grid boundary after decoding an HTTP problem', async () => {
    const controller = new AbortController()
    const response = json({ code: 'PREFERENCES_CONFLICT' }, 409)
    let decoded = false
    vi.spyOn(response, 'json').mockImplementation(async () => { decoded = true; return { code: 'PREFERENCES_CONFLICT' } })
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(response)
    const original = controller.signal.throwIfAborted.bind(controller.signal)
    let scheduled = false
    vi.spyOn(controller.signal, 'throwIfAborted').mockImplementation(() => {
      original()
      // Queue cancellation immediately after the first transport guard that observes
      // the decoded problem; the public grid boundary must check again.
      if (decoded && !scheduled) { scheduled = true; queueMicrotask(() => controller.abort()) }
    })
    await expect(grid().getDefinition('table', { signal: controller.signal })).rejects.toMatchObject({ name: 'AbortError' })
    expect(scheduled).toBe(true)
  })

  it.each(['json', 'blob', 'problem', 'network'] as const)('rejects stale %s completion after replacing the session', async kind => {
    const controller = new AbortController()
    const body = Promise.withResolvers<never>()
    const started = Promise.withResolvers<void>()
    const deferredRead = () => { started.resolve(); return body.promise }
    const response = kind === 'problem' ? json({ code: 'PREFERENCES_CONFLICT' }, 409) : json({})
    if (kind === 'json' || kind === 'problem') vi.spyOn(response, 'json').mockImplementation(deferredRead)
    if (kind === 'blob') vi.spyOn(response, 'blob').mockImplementation(deferredRead)
    vi.spyOn(globalThis, 'fetch').mockImplementation(kind === 'network' ? deferredRead : async () => response)
    const operation = kind === 'blob' ? grid().downloadExport('req', { signal: controller.signal })
      : kind === 'problem' ? grid().getDefinition('table', { signal: controller.signal })
        : requestSessionResult(path, epoch, controller.signal)
    const check = expect(operation).rejects.toMatchObject({ name: 'AbortError' })
    await started.promise
    login()
    body.reject(new Error('old session must not leak'))
    await check
  })

  it('rejects an old grid request when a cancelled body reader ignores AbortSignal', async () => {
    const late = Promise.withResolvers<Blob>()
    const started = Promise.withResolvers<void>()
    const response = new Response('csv')
    vi.spyOn(response, 'blob').mockImplementation(() => { started.resolve(); return late.promise })
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(response)
    const controller = new AbortController()
    const operation = grid().downloadExport('req', { signal: controller.signal })
    const check = expect(operation).rejects.toMatchObject({ name: 'AbortError' })
    await started.promise
    controller.abort()
    late.resolve(new Blob(['private']))
    await check
  })
})
