import { organizationFailure, organizationRequest, organizationSuccess, parseOrganizationId, parsePositiveBigintText,
  type OrganizationId, type OrganizationResult } from './organizationsApi'

export interface OrganizationRole { roleId: string; name: string; permissions: string[] }
export interface OrganizationMember { userId: number; isActive: boolean; roleIds: string[] }
export type InvitationState = 'pending' | 'consumed' | 'revoked' | 'expired'
export interface OrganizationInvitation { invitationId: string; targetUserId: number; issuerUserId: number; expiresAtUtc: string; state: InvitationState; roleIds: string[] }
export interface IssuedInvitation { invitationId: string; organizationId: OrganizationId; token: string; expiresAtUtc: string }

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value) ? value as Record<string, unknown> : null
}
function parseUserId(value: unknown): number | null {
  return typeof value === 'number' && Number.isInteger(value) && value > 0 && value <= 2147483647 ? value : null
}
export function parseUserIdText(value: string): number | null {
  return /^[1-9]\d{0,9}$/.test(value) ? parseUserId(Number(value)) : null
}
function roleIds(value: unknown): string[] | null {
  if (!Array.isArray(value)) return null
  const ids = value.map(row => parsePositiveBigintText(record(row)?.roleId))
  if (ids.some(id => id === null) || new Set(ids).size !== ids.length) return null
  return ids as string[]
}
function expiry(value: unknown): string | null {
  return typeof value === 'string' && Number.isFinite(Date.parse(value)) ? value : null
}
function validSecret(value: unknown): value is string {
  return typeof value === 'string' && /^[0-9a-f]{64}$/.test(value)
}
function scopedPath(id: OrganizationId, suffix: string): string | null {
  const validated = parseOrganizationId(id)
  return validated ? '/' + validated + suffix : null
}
function validRoleIds(ids: readonly string[]) {
  return ids.length <= 32 && ids.every(id => parsePositiveBigintText(id) !== null) && new Set(ids).size === ids.length
}
function parseRows<T>(value: unknown, parse: (row: Record<string, unknown>) => T | null,
  key: (row: T) => string | number): OrganizationResult<T[]> {
  if (!Array.isArray(value)) return organizationFailure('invalidResponse')
  const rows: T[] = []
  const keys = new Set<string | number>()
  for (const raw of value) {
    const row = record(raw)
    const parsed = row && parse(row)
    if (!parsed || keys.has(key(parsed))) return organizationFailure('invalidResponse')
    rows.push(parsed)
    keys.add(key(parsed))
  }
  return organizationSuccess(rows)
}
function parseRole(row: Record<string, unknown>): OrganizationRole | null {
  const roleId = parsePositiveBigintText(row.roleId)
  if (!roleId || typeof row.name !== 'string' || !row.name.trim() || !Array.isArray(row.permissions)) return null
  const permissions = row.permissions.map(value => record(value)?.code)
  if (permissions.some(code => typeof code !== 'string' || !code.trim()) || new Set(permissions).size !== permissions.length) return null
  return { roleId, name: row.name, permissions: permissions as string[] }
}
function parseMember(row: Record<string, unknown>): OrganizationMember | null {
  const userId = parseUserId(row.userId)
  const ids = roleIds(row.roles)
  if (!userId || typeof row.isActive !== 'boolean' || ids === null) return null
  return { userId, isActive: row.isActive, roleIds: ids }
}
function parseInvitation(row: Record<string, unknown>): OrganizationInvitation | null {
  const invitationId = parsePositiveBigintText(row.invitationId)
  const targetUserId = parseUserId(row.targetUserId)
  const issuerUserId = parseUserId(row.issuerUserId)
  const expiresAtUtc = expiry(row.expiresAtUtc)
  const ids = roleIds(row.roles)
  const state = row.state
  if (!invitationId || !targetUserId || !issuerUserId || !expiresAtUtc || ids === null
    || (state !== 'pending' && state !== 'consumed' && state !== 'revoked' && state !== 'expired')) return null
  return { invitationId, targetUserId, issuerUserId, expiresAtUtc, state, roleIds: ids }
}

export const organizationAdministrationApi = {
  async roles(id: OrganizationId, epoch: number, signal: AbortSignal): Promise<OrganizationResult<OrganizationRole[]>> {
    const path = scopedPath(id, '/roles')
    if (!path) return organizationFailure('invalidRequest')
    const result = await organizationRequest(path, epoch, signal)
    return result.ok ? parseRows(result.value, parseRole, row => row.roleId) : result
  },
  async members(id: OrganizationId, epoch: number, signal: AbortSignal): Promise<OrganizationResult<OrganizationMember[]>> {
    const path = scopedPath(id, '/members')
    if (!path) return organizationFailure('invalidRequest')
    const result = await organizationRequest(path, epoch, signal)
    return result.ok ? parseRows(result.value, parseMember, row => row.userId) : result
  },
  async invitations(id: OrganizationId, epoch: number, signal: AbortSignal): Promise<OrganizationResult<OrganizationInvitation[]>> {
    const path = scopedPath(id, '/invitations')
    if (!path) return organizationFailure('invalidRequest')
    const result = await organizationRequest(path, epoch, signal)
    return result.ok ? parseRows(result.value, parseInvitation, row => row.invitationId) : result
  },
  async setRole(id: OrganizationId, epoch: number, signal: AbortSignal, roleId: string | null,
    name: string, permissionCodes: readonly string[]): Promise<OrganizationResult<string>> {
    if ((roleId !== null && !parsePositiveBigintText(roleId)) || !name.trim() || name.trim().length > 100
      || permissionCodes.some(code => typeof code !== 'string' || !code.trim()) || new Set(permissionCodes).size !== permissionCodes.length)
      return organizationFailure('invalidRequest')
    // Permission codes are supplied by the actor's current effective grants, not a duplicated UI catalog.
    const path = scopedPath(id, '/roles' + (roleId === null ? '' : '/' + roleId))
    if (!path) return organizationFailure('invalidRequest')
    const result = await organizationRequest(path, epoch, signal, { method: roleId === null ? 'POST' : 'PUT',
      body: { name: name.trim(), permissionCodes } })
    if (!result.ok) return result
    const saved = parsePositiveBigintText(record(result.value)?.roleId)
    return saved && (roleId === null || roleId === saved) ? organizationSuccess(saved) : organizationFailure('invalidResponse')
  },
  async setMember(id: OrganizationId, epoch: number, signal: AbortSignal, userId: number,
    isActive: boolean, ids: readonly string[]): Promise<OrganizationResult<null>> {
    if (!parseUserId(userId) || !validRoleIds(ids) || (!isActive && ids.length > 0)) return organizationFailure('invalidRequest')
    const path = scopedPath(id, '/members/' + userId)
    if (!path) return organizationFailure('invalidRequest')
    const result = await organizationRequest(path, epoch, signal, { method: 'PUT', body: { isActive, roleIds: ids } })
    if (!result.ok) return result
    return result.value === null ? organizationSuccess(null) : organizationFailure('invalidResponse')
  },
  async issue(id: OrganizationId, epoch: number, signal: AbortSignal, targetUserId: number,
    ids: readonly string[]): Promise<OrganizationResult<IssuedInvitation>> {
    if (!parseUserId(targetUserId) || !validRoleIds(ids)) return organizationFailure('invalidRequest')
    const path = scopedPath(id, '/invitations')
    if (!path) return organizationFailure('invalidRequest')
    const result = await organizationRequest(path, epoch, signal, { method: 'POST', body: { targetUserId, roleIds: ids } })
    if (!result.ok) return result
    const row = record(result.value)
    const invitationId = parsePositiveBigintText(row?.invitationId)
    const organizationId = parseOrganizationId(row?.organizationId)
    const expiresAtUtc = expiry(row?.expiresAtUtc)
    if (!invitationId || organizationId !== id || !expiresAtUtc || !validSecret(row?.token)) return organizationFailure('invalidResponse')
    return organizationSuccess({ invitationId, organizationId, expiresAtUtc, token: row.token })
  },
  async revoke(id: OrganizationId, epoch: number, signal: AbortSignal, invitationId: string): Promise<OrganizationResult<null>> {
    if (!parsePositiveBigintText(invitationId)) return organizationFailure('invalidRequest')
    const path = scopedPath(id, '/invitations/' + invitationId)
    if (!path) return organizationFailure('invalidRequest')
    const result = await organizationRequest(path, epoch, signal, { method: 'DELETE' })
    if (!result.ok) return result
    return result.value === null ? organizationSuccess(null) : organizationFailure('invalidResponse')
  },
  // Acceptance intentionally has no selected organization lease: the signed recipient may not yet be a member.
  async accept(id: OrganizationId, epoch: number, signal: AbortSignal, token: string): Promise<OrganizationResult<OrganizationId>> {
    if (!validSecret(token)) return organizationFailure('invalidRequest')
    const path = scopedPath(id, '/invitations/accept')
    if (!path) return organizationFailure('invalidRequest')
    const result = await organizationRequest(path, epoch, signal, { method: 'POST', body: { token } })
    if (!result.ok) return result
    return parseOrganizationId(record(result.value)?.organizationId) === id ? organizationSuccess(id) : organizationFailure('invalidResponse')
  },
}
