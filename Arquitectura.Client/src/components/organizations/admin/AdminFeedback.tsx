import { InlineFeedback } from '@/shared/ui/operationalFeedback'
import { t, useUiLocale } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import type { OrganizationResult } from '@/services/organizationsApi'
import type { ActionNotice } from './useAdminAction'

export function ActionFeedback({ notice }: { notice: ActionNotice }) {
  useUiLocale()
  if (notice === 'saved') return <InlineFeedback tone="success" role="status" className="py-3">{t('organization.adminSaved')}</InlineFeedback>
  if (notice === 'unconfirmed') return <InlineFeedback tone="warning" role="alert" className="py-3">{t('organization.adminUnconfirmed')}</InlineFeedback>
  if (notice) return <InlineFeedback tone="destructive" role="alert" className="py-3">{problemMessage(notice.error, t('organization.adminFailed'))}</InlineFeedback>
  return null
}

export function QueryFeedback<T>({ query }: { query: { isPending: boolean; isError: boolean; isFetching?: boolean; isFetchedAfterMount?: boolean; data?: OrganizationResult<T> } }) {
  useUiLocale()
  if (query.isPending || (query.isFetching && query.isFetchedAfterMount === false)) return <p role="status" className="text-sm text-muted-foreground">{t('organization.loading')}</p>
  if (query.isError) return <InlineFeedback tone="destructive" role="alert" className="py-3">{t('organization.adminLoadFailed')}</InlineFeedback>
  if (query.data?.ok === false) return <InlineFeedback tone="destructive" role="alert" className="py-3">{problemMessage(query.data.error, t('organization.adminLoadFailed'))}</InlineFeedback>
  return null
}
