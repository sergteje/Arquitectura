import { organizationQueryKey,type OrganizationScope } from '@/components/organizations/organizationScope'
import type { QueryFilters } from '@tanstack/react-query'

/** Invalidate first page, count and every cursor/locale variant in one selected lease only. */
export function inboxFilters(scope:OrganizationScope):QueryFilters {
  const prefix=organizationQueryKey(scope,[]).slice(0,-1)
  return {queryKey:prefix,predicate:query=>query.queryKey[prefix.length+1]==='inbox'}
}
