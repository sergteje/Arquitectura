import { useUiLocale, t } from '@/lib/uiText'
import { ConfirmDialog } from './ConfirmDialog'
import type { useFormLeaveGuard } from './useFormLeaveGuard'

export function FormLeaveConfirmation({ guard, isDark }: {
  guard: ReturnType<typeof useFormLeaveGuard>
  isDark: boolean
}) {
  useUiLocale()
  return <ConfirmDialog
    isOpen={guard.confirmationOpen}
    isDark={isDark}
    isPending={false}
    title={t('forms.unsavedTitle')}
    description={t('forms.unsavedDescription')}
    confirmLabel={t('forms.discard')}
    cancelLabel={t('forms.continue')}
    closeOnConfirm={false}
    onOpenChange={open => { if (!open) guard.cancelLeave() }}
    onConfirm={guard.confirmLeave}
  />
}
