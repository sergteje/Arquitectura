import { useId, type ComponentProps, type ReactNode } from 'react'
import { Input } from './input'
import { Label } from './label'
import { cn } from '@/lib/utils'

type FieldProps = {
  id?: string
  label: ReactNode
  hint?: string
  error?: string
  fieldClassName?: string
  labelClassName?: string
  'aria-describedby'?: string
}

type ControlProps = {
  id: string
  'aria-invalid': boolean
  'aria-describedby': string | undefined
}

/** Field semantics only. Values, parsing, validation and submit remain in the owning form. */
function Field({ id, label, hint, error, fieldClassName, labelClassName,
  'aria-describedby': description, children }: FieldProps & { children: (props: ControlProps) => ReactNode }) {
  const generated = useId()
  const controlId = id ?? generated
  const hintId = hint ? controlId + '-hint' : undefined
  const errorId = error ? controlId + '-error' : undefined
  const describedBy = [description, hintId, errorId].filter(Boolean).join(' ') || undefined

  return (
    <div className={cn('space-y-2', fieldClassName)}>
      <Label htmlFor={controlId} className={labelClassName}>{label}</Label>
      {children({ id: controlId, 'aria-invalid': Boolean(error), 'aria-describedby': describedBy })}
      {hint && <p id={hintId} className="text-xs text-muted-foreground">{hint}</p>}
      {error && <p id={errorId} role="alert" className="text-sm text-destructive">{error}</p>}
    </div>
  )
}

type TextFieldProps = FieldProps & Omit<ComponentProps<typeof Input>, keyof FieldProps | 'aria-invalid'>

/** Also accepts native date/password/number types; decimal quantities can remain exact strings. */
export function TextField({ id, label, hint, error, fieldClassName, labelClassName,
  'aria-describedby': description, ...input }: TextFieldProps) {
  return (
    <Field {...{ id, label, hint, error, fieldClassName, labelClassName }} aria-describedby={description}>
      {control => <Input {...input} {...control} />}
    </Field>
  )
}

type SelectFieldProps = FieldProps & Omit<ComponentProps<'select'>, keyof FieldProps | 'aria-invalid'>

export function SelectField({ id, label, hint, error, fieldClassName, labelClassName,
  'aria-describedby': description, className, ...select }: SelectFieldProps) {
  return (
    <Field {...{ id, label, hint, error, fieldClassName, labelClassName }} aria-describedby={description}>
      {control => <select {...select} {...control} className={cn(
        'h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring disabled:cursor-not-allowed disabled:opacity-50',
        className,
      )}/>}
    </Field>
  )
}
