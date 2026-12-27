import { Plus } from 'lucide-react'
import { Button } from '@/components/ui/button'

interface PageHeaderProps {
  title: string
  description?: string
  actionLabel?: string
  onAction?: () => void
  isDark: boolean
}

export function PageHeader({ title, description, actionLabel, onAction }: PageHeaderProps) {
  return (
    <div className="flex min-w-0 flex-col gap-3 sm:flex-row sm:items-center sm:justify-between sm:gap-4">
      <div className="min-w-0">
        <h2 className="break-words text-2xl font-semibold tracking-tight text-foreground sm:text-3xl">
          {title}
        </h2>
        {description && (
          <p className="mt-1 break-words text-sm text-muted-foreground">
            {description}
          </p>
        )}
      </div>
      {onAction && actionLabel && (
        <Button
          type="button"
          onClick={onAction}
          size="lg"
          className="h-auto min-h-11 w-full shrink-0 whitespace-normal sm:min-h-10 sm:w-auto"
        >
          <Plus className="mr-2 h-4 w-4 shrink-0" aria-hidden="true" />
          {actionLabel}
        </Button>
      )}
    </div>
  )
}
