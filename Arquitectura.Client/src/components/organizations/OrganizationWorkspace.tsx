import { useId } from 'react'
import { RefreshCw } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { t, useUiLocale } from '@/lib/uiText'
import type { OrganizationId } from '@/services/organizationsApi'
import { useOrganizationScope } from './organizationScope'
import type { AccessFailure, OrganizationNavigation } from './useOrganizationNavigation'

function failureText(error?: AccessFailure, fallback = t('organization.unavailable')) {
  if (error?.status === 401 || error?.code === 'AUTH_REQUIRED') return t('organization.sessionRequired')
  if (error?.status === 403 || error?.code === 'ORGANIZATION_FORBIDDEN') return t('organization.denied')
  if (error?.kind === 'invalidResponse') return t('organization.invalidResponse')
  return fallback
}

function VerifiedPermissions({ permissions }: { permissions: readonly string[] }) {
  return permissions.length === 0
    ? <p className="text-sm text-muted-foreground">{t('organization.noPermissions')}</p>
    : <ul className="flex flex-wrap gap-2" aria-label={t('organization.permissions')}>
      {permissions.map(code => <li key={code} className="max-w-full break-all rounded-md bg-muted px-2 py-1 text-[0.8125rem] text-muted-foreground">{code}</li>)}
    </ul>
}

export function VerifiedSummary({ expanded = true }: { expanded?: boolean }) {
  useUiLocale()
  const scope = useOrganizationScope()
  return <section aria-label={t('organization.verified')} className="rounded-lg border bg-card p-2 space-y-2 sm:p-3 sm:space-y-3">
    <div className="flex flex-wrap items-center justify-between gap-2">
      <p role="status" className="rounded-md bg-success-muted px-2 py-1 text-sm font-medium text-success">{t('organization.verified')}</p>
      <p className="min-w-0 break-all text-sm tabular-nums text-muted-foreground">{t('organization.identifier', { id: scope.organizationId })}</p>
    </div>
    {expanded
      ? <div className="space-y-2 border-t pt-3">
        <p className="text-sm font-semibold">{t('organization.permissions')}</p>
        <VerifiedPermissions permissions={scope.permissions}/>
      </div>
      : <details className="border-t pt-2">
        <summary className="cursor-pointer rounded-sm text-sm font-medium focus-visible:outline-2 focus-visible:outline-ring">{t('organization.permissions')} ({scope.permissions.length})</summary>
        <div className="mt-2"><VerifiedPermissions permissions={scope.permissions}/></div>
      </details>}
  </section>
}

export function OrganizationSelector({ navigation, onSelect }: {
  navigation: OrganizationNavigation
  onSelect: (id: OrganizationId | null) => void
}) {
  useUiLocale()
  const id = useId()
  const { memberships, resolution, membershipKnown, membershipFailed, membershipList } = navigation
  return <section className="rounded-lg border bg-card p-3 text-card-foreground space-y-2" aria-label={t('organization.title')}>
    <div className="flex flex-wrap items-end gap-2 sm:gap-3">
      <div className="flex min-w-0 flex-1 flex-col gap-1 sm:min-w-48 sm:max-w-sm">
        <label htmlFor={id} className="text-sm font-semibold">{t('organization.select')}</label>
        <select id={id} className="h-9 max-sm:h-11 min-w-0 w-full rounded-md border border-input bg-card px-3 text-sm text-foreground focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-2"
          value={navigation.selectionValue} disabled={!membershipKnown || membershipFailed}
          onChange={event => {
            const value = event.target.value
            if (value === '') onSelect(null)
            else {
              const selected = membershipList.find(item => item.organizationId === value)
              if (selected && navigation.canSelect(selected.organizationId)) onSelect(selected.organizationId)
            }
          }}>
          <option value="">{t('organization.noneSelected')}</option>
          {membershipKnown && !membershipFailed && membershipList.map(item =>
            <option key={item.organizationId} value={item.organizationId}>{item.name}</option>)}
        </select>
      </div>
      <Button type="button" variant="outline" className="min-h-11 min-w-11 shrink-0 max-sm:px-2 sm:min-h-9" aria-label={t('organization.refresh')} title={t('organization.refresh')} onClick={navigation.refresh} disabled={memberships.isFetching || resolution.isFetching}>
        <RefreshCw className="size-4 sm:hidden" aria-hidden="true"/>
        <span className="max-sm:sr-only">{t('organization.refresh')}</span>
      </Button>
    </div>
    {!membershipKnown && <p role="status">{t('organization.loading')}</p>}
    {membershipFailed && <p role="alert">{failureText(memberships.data?.ok === false ? memberships.data.error : undefined, t('organization.loadFailed'))}</p>}
    {membershipKnown && !membershipFailed && membershipList.length === 0 && <p role="status">{t('organization.noMemberships')}</p>}
    {navigation.denied && <p role="alert">{failureText(navigation.failure)}</p>}
    {navigation.verifying && <p role="status">{t('organization.verifying')}</p>}
  </section>
}
