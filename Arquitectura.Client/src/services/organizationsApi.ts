import { API_BASE } from '@/lib/constants'
import { assertCurrentSession, getValidAccessToken } from '@/stores/authStore'
import { record, parsePositiveBigintText } from '@/shared/api/decoders'
import { sessionTransport } from '@/shared/api/sessionTransport'

export { parsePositiveBigintText } from '@/shared/api/decoders'

declare const organizationIdBrand: unique symbol
export type OrganizationId = string & { readonly [organizationIdBrand]: true }

export interface OrganizationMembership {
  organizationId: OrganizationId
  name: string
}

export interface OrganizationContext {
  organizationId: OrganizationId
  permissions: readonly string[]
}

export interface OrganizationFailure {
  ok: false
  error: {
    kind: 'http' | 'invalidResponse' | 'invalidRequest'
    status?: number
    code?: string
  }
}
export type OrganizationResult<T> = { ok: true; value: T } | OrganizationFailure

export function organizationFailure(kind: OrganizationFailure['error']['kind'], status?: number, code?: string): OrganizationFailure {
  return { ok: false, error: { kind, status, code } }
}
export function organizationSuccess<T>(value: T): OrganizationResult<T> { return { ok: true, value } }

export function parseOrganizationId(value: unknown): OrganizationId | null {
  return parsePositiveBigintText(value) as OrganizationId | null
}

// Expected HTTP/security/contract validation outcomes are data. Only transport/runtime
// exceptions and cancellation use the existing rejected-promise query path.
async function requestSession<T>(path: string, epoch: number, signal: AbortSignal,
  decode: (response: Response) => Promise<OrganizationResult<T>>, init: RequestInit = {}): Promise<OrganizationResult<T>> {
  const route = path.split('?')[0]
  if (!route.startsWith('/api/') || route.includes('\\') || route.includes('%') || route.split('/').some(part => part === '..' || part === '.')) return organizationFailure('invalidRequest')
  const transport = sessionTransport({ getAccessToken: () => getValidAccessToken(epoch), assertCurrent: () => assertCurrentSession(epoch) }, signal)
  try {
    const result = await transport.request(`${API_BASE}${path}`, { ...init, cache: 'no-store' }, { authorization: 'required' })
    transport.assertActive()
    if (!result.ok) return organizationFailure('http', result.status, result.problem?.code)
    return await decode(result.value)
  } finally {
    // Check at the public request boundary, after every asynchronous hop, including
    // response codes and malformed content that do not require a body read.
    transport.assertActive()
  }
}

async function jsonResult(response: Response, allowNoContent: boolean): Promise<OrganizationResult<unknown>> {
  if (response.status === 204) return allowNoContent ? organizationSuccess(null) : organizationFailure('invalidResponse')
  const body: unknown = await response.json().catch(() => null)
  return body === null ? organizationFailure('invalidResponse') : organizationSuccess(body)
}

export function requestSessionResult(path: string, epoch: number, signal: AbortSignal, init: RequestInit = {}): Promise<OrganizationResult<unknown>> {
  return requestSession(path, epoch, signal, response => jsonResult(response, true), init)
}

/** Authenticated binary response; expected HTTP problems remain Result values. */
export function requestSessionBlob(path: string, epoch: number, signal: AbortSignal, contentType: string): Promise<OrganizationResult<Blob>> {
  return requestSession(path, epoch, signal, async response => {
    if (response.headers.get('Content-Type')?.split(';')[0].trim().toLowerCase() !== contentType) return organizationFailure('invalidResponse')
    const blob = await response.blob()
    return blob.size > 0 ? organizationSuccess(blob) : organizationFailure('invalidResponse')
  })
}

export function organizationRequest(path: string, epoch: number, signal: AbortSignal,
  request?: { method: 'POST' | 'PUT' | 'DELETE'; body?: unknown }): Promise<OrganizationResult<unknown>> {
  return requestSession('/api/organizations' + path, epoch, signal, response => jsonResult(response, !!request), {
    method: request?.method ?? 'GET',
    headers: request?.body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: request?.body === undefined ? undefined : JSON.stringify(request.body),
  })
}

export const organizationsApi = {
  async memberships(epoch: number, signal: AbortSignal): Promise<OrganizationResult<OrganizationMembership[]>> {
    const result = await organizationRequest('', epoch, signal)
    assertCurrentSession(epoch)
    signal.throwIfAborted()
    if (!result.ok) return result
    if (!Array.isArray(result.value)) return organizationFailure('invalidResponse')
    const memberships: OrganizationMembership[] = []
    const ids = new Set<OrganizationId>()
    for (const value of result.value) {
      const row = record(value)
      const organizationId = parseOrganizationId(row?.organizationId)
      if (!organizationId || typeof row?.name !== 'string' || !row.name.trim() || ids.has(organizationId)) {
        return organizationFailure('invalidResponse')
      }
      ids.add(organizationId)
      memberships.push({ organizationId, name: row.name })
    }
    return organizationSuccess(memberships)
  },

  async resolve(id: OrganizationId, epoch: number, signal: AbortSignal): Promise<OrganizationResult<OrganizationContext>> {
    const validated = parseOrganizationId(id)
    if (!validated) return organizationFailure('invalidRequest')
    const path = '/' + validated
    const resolved = await organizationRequest(path + '/context', epoch, signal)
    assertCurrentSession(epoch)
    signal.throwIfAborted()
    if (!resolved.ok) return resolved
    const context = record(resolved.value)
    if (parseOrganizationId(context?.organizationId) !== id) return organizationFailure('invalidResponse')
    const grants = await organizationRequest(path + '/permissions', epoch, signal)
    assertCurrentSession(epoch)
    signal.throwIfAborted()
    if (!grants.ok) return grants
    if (!Array.isArray(grants.value)) return organizationFailure('invalidResponse')
    const permissions = new Set<string>()
    for (const value of grants.value) {
      const code = record(value)?.code
      if (typeof code !== 'string' || !code.trim()) return organizationFailure('invalidResponse')
      permissions.add(code)
    }
    return organizationSuccess({ organizationId: id, permissions: [...permissions].sort() })
  },
}
