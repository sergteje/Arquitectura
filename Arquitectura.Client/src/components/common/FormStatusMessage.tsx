import { useUiLocale, t } from '@/lib/uiText'
import type { FormStatus } from './useFormLeaveGuard'

/** Screen-reader friendly status for any validated editor. */
export function FormStatusMessage({ dirty, saving }: FormStatus) {
  useUiLocale()
  return (
    <p role="status" aria-live="polite" className="text-sm text-muted-foreground">
      {saving ? t('forms.saving') : dirty ? t('forms.unsaved') : null}
    </p>
  )
}
