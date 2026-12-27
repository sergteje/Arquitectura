import { organizationQueryFilters,type OrganizationScope } from '@/components/organizations/organizationScope'
import type { QueryFilters } from '@tanstack/react-query'

/** Invalidate first page, count and every cursor/locale variant in one selected lease only. */
export function inboxFilters(scope:OrganizationScope):QueryFilters {
  return organizationQueryFilters(scope, ['inbox'])
}
