import { organizationFailure, organizationRequest, organizationSuccess, type OrganizationResult } from '@/services/organizationsApi'
import type { OrganizationScope } from '../organizationScope'
import { parseWorkContext, type WorkContext, type WorkContextMutation } from './workContextModel'

function decode(result: OrganizationResult<unknown>): OrganizationResult<WorkContext> {
  if (!result.ok) return result
  const value = parseWorkContext(result.value)
  return value === null ? organizationFailure('invalidResponse') : organizationSuccess(value)
}

function path(scope: OrganizationScope) {
  return '/' + scope.organizationId + '/work-context'
}

export async function readWorkContext(scope: OrganizationScope, signal: AbortSignal) {
  return decode(await organizationRequest(path(scope), scope.sessionEpoch, signal))
}

export async function mutateWorkContext(scope: OrganizationScope, signal: AbortSignal, body: WorkContextMutation) {
  return decode(await organizationRequest(path(scope), scope.sessionEpoch, signal, { method: 'POST', body }))
}
