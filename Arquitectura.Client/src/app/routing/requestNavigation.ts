import { useNavigate } from 'react-router-dom'
import { parsePositiveBigintText, useOrganizationScope } from '@/modules/organizations'
import { canReadRequests, scopedPath } from './navigation'

export function useOpenRequest() {
  const scope = useOrganizationScope()
  const navigate = useNavigate()
  return (value: string) => {
    const id = parsePositiveBigintText(value)
    if (id && scope.isCurrent() && canReadRequests(scope.permissions))
      navigate(`${scopedPath('requests', scope.organizationId)}?requestId=${id}`)
  }
}

