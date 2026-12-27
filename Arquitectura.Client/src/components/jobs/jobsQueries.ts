import { organizationQueryFilters, type OrganizationScope } from '@/components/organizations/organizationScope'
import type { QueryFilters } from '@tanstack/react-query'
import { isActiveJob,type ScopedJob } from '@/services/organizationJobsApi'

/** Scope prefix excludes locale so a mutation invalidates every localized jobs page. */
export function scopedJobsFilters(scope:OrganizationScope):QueryFilters {
  return organizationQueryFilters(scope, ['jobs'])
}

export interface JobPollWindow { key:string; until:number }
/** Poll a moving set of active jobs for at most five minutes before a manual refresh. */
export function jobPolling(items:readonly ScopedJob[],previous:JobPollWindow,now:number) {
  const key=items.filter(job=>isActiveJob(job.state)&&(job.expiresAt===null||Date.parse(job.expiresAt)>now)).map(job=>`${job.kind}:${job.id}`).sort().join(',')
  const window=key===previous.key?previous:{key,until:key?now+5*60_000:0}
  return {window,interval:key&&now<window.until?3000 as const:false as const}
}
