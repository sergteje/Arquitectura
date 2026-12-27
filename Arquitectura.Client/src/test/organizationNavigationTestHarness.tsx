import { useState, type ReactNode } from 'react'
import { OrganizationSelector, VerifiedSummary } from '@/components/organizations/OrganizationWorkspace'
import { useOrganizationNavigation } from '@/components/organizations/useOrganizationNavigation'
import { OrganizationScopeBoundary } from '@/components/organizations/OrganizationScopeBoundary'
import { OrganizationAdmin } from '@/components/organizations/OrganizationAdmin'
import { OrganizationInvitationAcceptance } from '@/components/organizations/OrganizationInvitationAcceptance'
import { isCurrentSession, useAuthStore } from '@/stores/authStore'
import type { OrganizationId } from '@/services/organizationsApi'

interface Props { children?: ReactNode; administration?: boolean }

function SelectionController({ id, onSelect, epoch, userId, children, administration }: Props & {
  id: OrganizationId | null
  onSelect: (id: OrganizationId | null) => void
  epoch: number
  userId: number
}) {
  const navigation = useOrganizationNavigation(id, epoch, userId, isCurrentSession)
  return <>
    <OrganizationSelector navigation={navigation} onSelect={next => {
      if (next && next === id) navigation.retrySelection(next)
      else onSelect(next)
    }}/>
    {navigation.verified && <OrganizationScopeBoundary {...navigation.verified}>
      <VerifiedSummary/>
      {administration && <OrganizationAdmin onAccessChanged={navigation.refresh}/>}
      {children}
    </OrganizationScopeBoundary>}
    {administration && !id && <OrganizationInvitationAcceptance epoch={epoch} userId={userId} onRefreshMemberships={navigation.refresh}/>}
  </>
}

function SessionHarness({ epoch, userId, ...props }: Props & { epoch: number; userId: number }) {
  const [id, setId] = useState<OrganizationId | null>(null)
  return <SelectionController key={id ?? 'global'} id={id} onSelect={setId} epoch={epoch} userId={userId} {...props}/>
}

/** Exercise the real keyed controller, selector, scope boundary and targeted feature. */
export function OrganizationNavigationHarness(props: Props) {
  const epoch = useAuthStore(state => state.sessionEpoch)
  const user = useAuthStore(state => state.user)
  return user ? <SessionHarness key={epoch} epoch={epoch} userId={user.id} {...props}/> : null
}
