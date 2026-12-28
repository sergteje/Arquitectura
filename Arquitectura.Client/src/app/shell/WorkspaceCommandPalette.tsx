import { useNavigate } from 'react-router-dom'
import { CommandPalette } from '@/components/ui/command-palette'
import { globalRoutes, globalPath, scopedPath, visibleScopedRoutes, navigationGroupLabels } from '@/app/routing/navigation'
import type { OrganizationId } from '@/modules/organizations'

export function WorkspaceCommandPalette({ scope, requestSearchAvailable = false }: { scope?: { organizationId: OrganizationId; permissions: readonly string[] }; requestSearchAvailable?: boolean }) {
  const navigate = useNavigate()
  const global = globalRoutes.map(route => ({ id: 'global:' + route.id, labelKey: route.labelKey,
    groupKey: navigationGroupLabels[route.group], href: globalPath(route.id) }))
  const scoped = scope ? visibleScopedRoutes(scope.permissions).map(route => ({
    id: 'scope:' + route.id, labelKey: route.labelKey, groupKey: navigationGroupLabels[route.group],
    href: scopedPath(route.id, scope.organizationId),
  })) : []
  const entries = [...global, ...scoped]
  return <CommandPalette entries={entries} shortcut={requestSearchAvailable ? 'alternate' : 'primary'} onChoose={id => {
    const entry = entries.find(candidate => candidate.id === id)
    if (entry) void navigate(entry.href)
  }}/>
}
