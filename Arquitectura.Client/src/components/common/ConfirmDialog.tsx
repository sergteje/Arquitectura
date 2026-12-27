import { useUiLocale, t } from '@/lib/uiText'
import { Loader2 } from 'lucide-react'
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '@/components/ui/alert-dialog'

interface ConfirmDialogProps {
  isOpen: boolean
  isDark: boolean
  isPending: boolean
  title?: string
  description?: string
  confirmLabel?: string
  cancelLabel?: string
  variant?: 'default' | 'danger'
  closeOnConfirm?: boolean
  onOpenChange: (open: boolean) => void
  onConfirm: () => void
}

export function ConfirmDialog({ 
  isOpen, 
  isPending,
  title = t('common.confirmTitle'),
  description = t('common.irreversible'),
  confirmLabel = t('common.confirm'),
  cancelLabel = t('common.cancel'),
  variant = 'danger',
  closeOnConfirm = true,
  onOpenChange, 
  onConfirm
}: ConfirmDialogProps) {
  useUiLocale()
  const confirmClass = variant === 'danger'
    ? 'bg-destructive-action text-destructive-foreground hover:bg-destructive-hover'
    : undefined

  return (
    <AlertDialog open={isOpen} onOpenChange={onOpenChange}>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>
            {title}
          </AlertDialogTitle>
          <AlertDialogDescription>
            {description}
          </AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>
            {cancelLabel}
          </AlertDialogCancel>
          <AlertDialogAction 
            onClick={event => { if (!closeOnConfirm) event.preventDefault(); onConfirm() }} 
            className={confirmClass}
            aria-busy={isPending}
          >
            {isPending ? <Loader2 aria-hidden="true" className="mr-2 size-4 motion-safe:animate-spin" /> : null}
            {confirmLabel}
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}

// Alias for backwards compatibility
export const DeleteDialog = ConfirmDialog