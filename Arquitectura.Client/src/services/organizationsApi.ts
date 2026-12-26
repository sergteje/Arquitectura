import { API_BASE } from '@/lib/constants'
import { assertCurrentSession, getValidAccessToken } from '@/stores/authStore'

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

/** The server contract is a canonical, positive SQL BIGINT represented as decimal text. */
export function parsePositiveBigintText(value: unknown): string | null {
  if (typeof value !== 'string' || !/^[1-9]\d{0,18}$/.test(value)
    || (value.length === 19 && value > '9223372036854775807')) return null
  return value
}

export function parseOrganizationId(value: unknown): OrganizationId | null {
  return parsePositiveBigintText(value) as OrganizationId | null
}

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value) ? value as Record<string, unknown> : null
}

// Expected HTTP/security/contract validation outcomes are data. Only transport/runtime
// exceptions and cancellation use the existing rejected-promise query path.
async function requestSessionResponse(path: string, epoch: number, signal: AbortSignal, init: RequestInit = {}): Promise<OrganizationResult<Response>> {
  const route = path.split('?')[0]
  if (!route.startsWith('/api/') || route.includes('\\') || route.includes('%') || route.split('/').some(part => part === '..' || part === '.')) return organizationFailure('invalidRequest')
  assertCurrentSession(epoch)
  signal.throwIfAborted()
  const token = await getValidAccessToken(epoch)
  assertCurrentSession(epoch)
  signal.throwIfAborted()
  if (!token) return organizationFailure('http', 401, 'AUTH_REQUIRED')
  const headers = new Headers(init.headers)
  headers.set('Authorization', `Bearer ${token}`)
  const response = await fetch(`${API_BASE}${path}`, { ...init, headers, signal, cache: 'no-store' })
  assertCurrentSession(epoch)
  signal.throwIfAborted()
  if (!response.ok) {
    const problem = record(await response.json().catch(() => null))
    assertCurrentSession(epoch)
    signal.throwIfAborted()
    return organizationFailure('http', response.status, typeof problem?.code === 'string' ? problem.code : undefined)
  }
  return organizationSuccess(response)
}

export async function requestSessionResult(path: string, epoch: number, signal: AbortSignal, init: RequestInit = {}): Promise<OrganizationResult<unknown>> {
  const result = await requestSessionResponse(path, epoch, signal, init)
  if (!result.ok) return result
  if (result.value.status === 204) return organizationSuccess(null)
  const body: unknown = await result.value.json().catch(() => null)
  assertCurrentSession(epoch)
  signal.throwIfAborted()
  return body === null ? organizationFailure('invalidResponse') : organizationSuccess(body)
}

/** Authenticated binary response; expected HTTP problems remain Result values. */
export async function requestSessionBlob(path: string, epoch: number, signal: AbortSignal, contentType: string): Promise<OrganizationResult<Blob>> {
  const result = await requestSessionResponse(path, epoch, signal)
  if (!result.ok) return result
  if (result.value.headers.get('Content-Type')?.split(';')[0].trim().toLowerCase() !== contentType) return organizationFailure('invalidResponse')
  const blob = await result.value.blob()
  assertCurrentSession(epoch)
  signal.throwIfAborted()
  return blob.size > 0 ? organizationSuccess(blob) : organizationFailure('invalidResponse')
}

export async function organizationRequest(path: string, epoch: number, signal: AbortSignal,
  request?: { method: 'POST' | 'PUT' | 'DELETE'; body?: unknown }): Promise<OrganizationResult<unknown>> {
  const result = await requestSessionResult('/api/organizations' + path, epoch, signal, {
    method: request?.method ?? 'GET',
    headers: request?.body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: request?.body === undefined ? undefined : JSON.stringify(request.body),
  })
  return !request && result.ok && result.value === null ? organizationFailure('invalidResponse') : result
}

export const organizationsApi = {
  async memberships(epoch: number, signal: AbortSignal): Promise<OrganizationResult<OrganizationMembership[]>> {
    const result = await organizationRequest('', epoch, signal)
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
    if (!resolved.ok) return resolved
    const context = record(resolved.value)
    if (parseOrganizationId(context?.organizationId) !== id) return organizationFailure('invalidResponse')
    const grants = await organizationRequest(path + '/permissions', epoch, signal)
    if (!grants.ok) return grants
    if (!Array.isArray(grants.value)) return organizationFailure('invalidResponse')
    const permissions = new Set<string>()
    for (const value of grants.value) {
      const code = record(value)?.code
      if (typeof code !== 'string' || !code.trim()) return organizationFailure('invalidResponse')
      permissions.add(code)
    }
    assertCurrentSession(epoch)
    signal.throwIfAborted()
    return organizationSuccess({ organizationId: id, permissions: [...permissions].sort() })
  },
}
