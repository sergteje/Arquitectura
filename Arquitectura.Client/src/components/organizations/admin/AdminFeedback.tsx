import { t, useUiLocale } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import type { OrganizationResult } from '@/services/organizationsApi'
import type { ActionNotice } from './useAdminAction'

export function ActionFeedback({ notice }: { notice: ActionNotice }) {
  useUiLocale()
  if (notice === 'saved') return <p role="status">{t('organization.adminSaved')}</p>
  if (notice === 'unconfirmed') return <p role="alert">{t('organization.adminUnconfirmed')}</p>
  if (notice) return <p role="alert">{problemMessage(notice.error, t('organization.adminFailed'))}</p>
  return null
}

export function QueryFeedback<T>({ query }: { query: { isPending: boolean; isError: boolean; isFetching?: boolean; isFetchedAfterMount?: boolean; data?: OrganizationResult<T> } }) {
  useUiLocale()
  if (query.isPending || (query.isFetching && query.isFetchedAfterMount === false)) return <p role="status">{t('organization.loading')}</p>
  if (query.isError) return <p role="alert">{t('organization.adminLoadFailed')}</p>
  if (query.data?.ok === false) return <p role="alert">{problemMessage(query.data.error, t('organization.adminLoadFailed'))}</p>
  return null
}
