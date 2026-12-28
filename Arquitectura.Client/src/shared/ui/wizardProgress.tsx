import { Check } from 'lucide-react'
import { cn } from '@/lib/utils'
import { t, useUiLocale } from '@/lib/uiText'

/** Controlled, presentational steps. Validation and navigation belong to the owning feature. */
export function WizardProgress({ steps, activeId, label }: {
  steps: readonly { id: string; label: string }[]
  activeId: string
  label: string
}) {
  useUiLocale()
  const active = steps.findIndex(step => step.id === activeId)
  return <div className="space-y-2">
    <ol aria-label={label} className="grid min-w-0 grid-cols-2 gap-2 sm:grid-cols-[repeat(auto-fit,minmax(7rem,1fr))]">
      {steps.map((step, index) => {
        const current = index === active
        const complete = index < active
        return <li key={step.id} aria-current={current ? 'step' : undefined}
          className={cn('min-w-0 rounded-md border p-2 text-xs', current && 'border-primary bg-accent text-accent-foreground', !current && !complete && 'text-muted-foreground')}>
          <span className="flex items-center gap-1.5 font-semibold break-words">
            {complete ? <Check className="size-4 shrink-0 text-success" aria-hidden="true"/> : <span aria-hidden="true" className="shrink-0 tabular-nums">{index + 1}.</span>}
            {step.label}
          </span>
          <span className="mt-1 block">{t(complete ? 'wizard.completed' : current ? 'wizard.current' : 'wizard.upcoming')}</span>
        </li>
      })}
    </ol>
    {active >= 0 && <p role="status" className="text-sm font-medium text-muted-foreground">{t('wizard.progress', { step: active + 1, total: steps.length, label: steps[active].label })}</p>}
  </div>
}
