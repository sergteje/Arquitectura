import { useId, type ComponentProps, type ReactNode } from 'react'
import { Input } from './input'
import { Label } from './label'
import { cn } from '@/lib/utils'

export type FieldProps = {
  id?: string
  label: ReactNode
  hint?: string
  error?: string
  fieldClassName?: string
  labelClassName?: string
  'aria-describedby'?: string
  'aria-invalid'?: boolean
}

type ControlProps = {
  id: string
  'aria-invalid': boolean
  'aria-describedby': string | undefined
}

/** Field semantics only. Values, parsing, validation and submit remain in the owning form. */
export function Field({ id, label, hint, error, fieldClassName, labelClassName,
  'aria-describedby': description, 'aria-invalid': invalid, children }: FieldProps & { children: (props: ControlProps) => ReactNode }) {
  const generated = useId()
  const controlId = id ?? generated
  const hintId = hint ? controlId + '-hint' : undefined
  const errorId = error ? controlId + '-error' : undefined
  const describedBy = [description, hintId, errorId].filter(Boolean).join(' ') || undefined

  return (
    <div className={cn('space-y-1.5', fieldClassName)}>
      <Label htmlFor={controlId} className={labelClassName}>{label}</Label>
      {children({ id: controlId, 'aria-invalid': Boolean(error) || Boolean(invalid), 'aria-describedby': describedBy })}
      {hint && <p id={hintId} className="text-[0.8125rem] text-muted-foreground">{hint}</p>}
      {error && <p id={errorId} role="alert" className="text-sm text-destructive">{error}</p>}
    </div>
  )
}

type TextFieldProps = FieldProps & Omit<ComponentProps<typeof Input>, keyof FieldProps>

/** Also accepts native date/password/number types; decimal quantities can remain exact strings. */
export function TextField({ id, label, hint, error, fieldClassName, labelClassName,
  'aria-describedby': description, 'aria-invalid': invalid, ...input }: TextFieldProps) {
  return (
    <Field {...{ id, label, hint, error, fieldClassName, labelClassName }} aria-describedby={description} aria-invalid={invalid}>
      {control => <Input {...input} {...control} />}
    </Field>
  )
}

type SelectFieldProps = FieldProps & Omit<ComponentProps<'select'>, keyof FieldProps>

export function SelectField({ id, label, hint, error, fieldClassName, labelClassName,
  'aria-describedby': description, 'aria-invalid': invalid, className, ...select }: SelectFieldProps) {
  return (
    <Field {...{ id, label, hint, error, fieldClassName, labelClassName }} aria-describedby={description} aria-invalid={invalid}>
      {control => <select {...select} {...control} className={cn(
        'h-9 w-full rounded-md border border-input bg-card px-3 text-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background aria-invalid:border-destructive disabled:cursor-not-allowed disabled:opacity-50',
        className,
      )}/>}
    </Field>
  )
}

type DecimalFieldProps = Omit<TextFieldProps, 'type' | 'inputMode' | 'value' | 'defaultValue' | 'onChange'> & {
  value: string
  onValueChange: (value: string) => void
}

/** Controlled exact decimal draft: never coerce, normalize, or reject partial text.
 * The owning domain still decides precision, separator, sign and validity. */
export function DecimalField({ value, onValueChange, ...props }: DecimalFieldProps) {
  return <TextField {...props} type="text" inputMode="decimal"
    value={value} onChange={event => onValueChange(event.target.value)} />
}
