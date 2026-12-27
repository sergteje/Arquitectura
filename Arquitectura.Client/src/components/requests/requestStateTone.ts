import type { LabRequestState } from '@/services/labRequestsApi'
import type { StatusTone } from '@/shared/ui/operationalFeedback'

/** One display mapping for history, trace and audit. All labels remain localized at the call site. */
export const requestStateTone: Readonly<Record<LabRequestState, StatusTone>> = {
  draft: 'neutral',
  submitted: 'info',
  approved: 'success',
  rejected: 'destructive',
  executed: 'success',
}
