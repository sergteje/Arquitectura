import { useUiLocale, t } from '@/lib/uiText'
import { cn } from '@/lib/utils'
import type { FormStatus } from './useFormLeaveGuard'

/** Screen-reader friendly status for any validated editor. */
export function FormStatusMessage({ dirty, saving }: FormStatus) {
  useUiLocale()
  return (
    <p role="status" aria-live="polite" className={cn('text-sm', saving ? 'text-info' : dirty ? 'text-warning' : 'text-muted-foreground')}>
      {saving ? t('forms.saving') : dirty ? t('forms.unsaved') : null}
    </p>
  )
}
