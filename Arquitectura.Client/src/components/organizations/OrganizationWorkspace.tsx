import { useId } from 'react'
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

export function VerifiedSummary() {
  useUiLocale()
  const scope = useOrganizationScope()
  return <section aria-label={t('organization.verified')} className="space-y-2">
    <p role="status" className="font-medium">{t('organization.verified')}</p>
    <p className="text-sm">{t('organization.identifier', { id: scope.organizationId })}</p>
    <p className="text-sm font-medium">{t('organization.permissions')}</p>
    {scope.permissions.length === 0
      ? <p className="text-sm">{t('organization.noPermissions')}</p>
      : <ul className="flex flex-wrap gap-2" aria-label={t('organization.permissions')}>
        {scope.permissions.map(code => <li key={code} className="rounded border px-2 py-1 text-xs">{code}</li>)}
      </ul>}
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
    <div className="flex flex-wrap items-end gap-3">
      <div className="flex flex-col gap-1">
        <label htmlFor={id} className="text-sm font-medium">{t('organization.select')}</label>
        <select id={id} className="rounded-md border bg-background px-3 py-2 text-sm text-foreground"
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
      <Button type="button" variant="outline" onClick={navigation.refresh} disabled={memberships.isFetching || resolution.isFetching}>
        {t('organization.refresh')}
      </Button>
    </div>
    {!membershipKnown && <p role="status">{t('organization.loading')}</p>}
    {membershipFailed && <p role="alert">{failureText(memberships.data?.ok === false ? memberships.data.error : undefined, t('organization.loadFailed'))}</p>}
    {membershipKnown && !membershipFailed && membershipList.length === 0 && <p role="status">{t('organization.noMemberships')}</p>}
    {navigation.denied && <p role="alert">{failureText(navigation.failure)}</p>}
    {navigation.verifying && <p role="status">{t('organization.verifying')}</p>}
  </section>
}
