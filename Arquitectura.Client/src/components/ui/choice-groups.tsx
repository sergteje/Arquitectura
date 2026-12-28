import { useId, type ReactNode } from 'react'
import { Button } from './button'
import { cn } from '@/lib/utils'

type Choice = { value: string; label: ReactNode; disabled?: boolean }

interface GroupProps {
  label: ReactNode
  options: readonly Choice[]
  disabled?: boolean
  className?: string
}

/** Exclusive native choices share a name; browser radio keyboard interaction is preserved. */
export function RadioGroup({ label, options, value, onValueChange, disabled, required, name, className }: GroupProps & {
  value: string; onValueChange: (value: string) => void; required?: boolean; name?: string
}) {
  const generated = useId()
  const radioName = name ?? generated
  return <fieldset disabled={disabled} className={cn('min-w-0 space-y-2', className)}>
    <legend className="text-sm font-medium">{label}</legend>
    <div className="flex min-w-0 flex-wrap gap-2">
      {options.map(option => <label key={option.value} className={cn(
        'flex min-h-11 cursor-pointer items-center gap-2 rounded-md border px-3 text-sm sm:min-h-9',
        value === option.value ? 'border-primary bg-primary/10' : 'border-input bg-card',
        (disabled || option.disabled) && 'cursor-not-allowed opacity-50',
      )}>
        <input type="radio" name={radioName} value={option.value} checked={value === option.value}
          required={required} disabled={option.disabled} onChange={() => onValueChange(option.value)}
          className="size-4 shrink-0 accent-primary focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2"/>
        <span className="min-w-0 break-words">{option.label}</span>
      </label>)}
    </div>
  </fieldset>
}

/** Independent toggle buttons use native Tab/Space, not radio or tablist roles. */
export function ToggleGroup({ label, options, values, onValuesChange, disabled, className }: GroupProps & {
  values: readonly string[]; onValuesChange: (values: string[]) => void
}) {
  return <fieldset disabled={disabled} className={cn('min-w-0 space-y-2', className)}>
    <legend className="text-sm font-medium">{label}</legend>
    <div className="flex min-w-0 flex-wrap gap-2">
      {options.map(option => {
        const selected = values.includes(option.value)
        return <Button key={option.value} type="button" aria-pressed={selected}
          disabled={option.disabled} variant={selected ? 'default' : 'outline'} className="max-sm:min-h-11"
          onClick={() => onValuesChange(selected ? values.filter(value => value !== option.value) : [...values, option.value])}>{option.label}</Button>
      })}
    </div>
  </fieldset>
}
