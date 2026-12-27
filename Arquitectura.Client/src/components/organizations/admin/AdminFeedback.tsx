import { t, useUiLocale } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import type { OrganizationResult } from '@/services/organizationsApi'
import type { ActionNotice } from './useAdminAction'

export function ActionFeedback({ notice }: { notice: ActionNotice }) {
  useUiLocale()
  if (notice === 'saved') return <p role="status" className="rounded-md bg-success-muted p-3 text-sm text-success">{t('organization.adminSaved')}</p>
  if (notice === 'unconfirmed') return <p role="alert" className="break-words rounded-md bg-warning-muted p-3 text-sm text-warning">{t('organization.adminUnconfirmed')}</p>
  if (notice) return <p role="alert" className="break-words rounded-md bg-destructive-muted p-3 text-sm text-destructive">{problemMessage(notice.error, t('organization.adminFailed'))}</p>
  return null
}

export function QueryFeedback<T>({ query }: { query: { isPending: boolean; isError: boolean; isFetching?: boolean; isFetchedAfterMount?: boolean; data?: OrganizationResult<T> } }) {
  useUiLocale()
  if (query.isPending || (query.isFetching && query.isFetchedAfterMount === false)) return <p role="status" className="text-sm text-muted-foreground">{t('organization.loading')}</p>
  if (query.isError) return <p role="alert" className="break-words rounded-md bg-destructive-muted p-3 text-sm text-destructive">{t('organization.adminLoadFailed')}</p>
  if (query.data?.ok === false) return <p role="alert" className="break-words rounded-md bg-destructive-muted p-3 text-sm text-destructive">{problemMessage(query.data.error, t('organization.adminLoadFailed'))}</p>
  return null
}
