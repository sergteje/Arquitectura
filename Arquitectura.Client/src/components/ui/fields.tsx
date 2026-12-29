import { forwardRef, useId, type ComponentProps, type ReactNode } from 'react'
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

type InputGroupProps = { prefix?: ReactNode; suffix?: ReactNode; actions?: ReactNode }

/** Visual adornments do not alter the native input's label, value, or form submission.
 * Units that convey meaning also belong in the field label or accessible description. */
export function InputGroup({ prefix, suffix, actions, invalid, disabled, children }: InputGroupProps & {
  invalid?: boolean; disabled?: boolean; children: ReactNode
}) {
  return <div data-invalid={invalid || undefined} className={cn(
    'flex min-w-0 items-center rounded-md border border-input bg-card transition-colors',
    'focus-within:border-ring data-[invalid=true]:border-destructive', disabled && 'opacity-50',
  )}>
    {prefix !== undefined && <span aria-hidden="true" className="shrink-0 border-r border-input px-3 text-sm text-muted-foreground">{prefix}</span>}
    {children}
    {suffix !== undefined && <span aria-hidden="true" className="shrink-0 border-l border-input px-3 text-sm text-muted-foreground">{suffix}</span>}
    {actions !== undefined && <span className="flex shrink-0 items-center gap-1 border-l border-input p-0.5">{actions}</span>}
  </div>
}

type TextFieldProps = FieldProps & Omit<ComponentProps<typeof Input>, keyof FieldProps> & { inputGroup?: InputGroupProps }

/** Also accepts native date/password/number types; decimal quantities can remain exact strings. */
export function TextField({ id, label, hint, error, fieldClassName, labelClassName,
  'aria-describedby': description, 'aria-invalid': invalid, inputGroup, ...input }: TextFieldProps) {
  return (
    <Field {...{ id, label, hint, error, fieldClassName, labelClassName }} aria-describedby={description} aria-invalid={invalid}>
      {control => inputGroup ? <InputGroup {...inputGroup} invalid={control['aria-invalid']} disabled={input.disabled}>
        <Input {...input} {...control} className={cn(
          'min-w-0 flex-1 rounded-none border-0 bg-transparent focus-visible:ring-inset focus-visible:ring-offset-0 disabled:opacity-100',
          input.className,
        )}/>
      </InputGroup> : <Input {...input} {...control} />}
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

type TextareaProps = ComponentProps<'textarea'>

export const Textarea = forwardRef<HTMLTextAreaElement, TextareaProps>(({ className, ...props }, ref) => (
  <textarea ref={ref} {...props} className={cn(
    'min-h-24 w-full resize-y rounded-md border border-input bg-card p-3 text-sm transition-colors',
    'placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background',
    'aria-invalid:border-destructive disabled:cursor-not-allowed disabled:opacity-50 read-only:bg-muted',
    className,
  )}/>
))
Textarea.displayName = 'Textarea'

type TextareaFieldProps = FieldProps & Omit<TextareaProps, keyof FieldProps>

export function TextareaField({ id, label, hint, error, fieldClassName, labelClassName,
  'aria-describedby': description, 'aria-invalid': invalid, ...textarea }: TextareaFieldProps) {
  return <Field {...{ id, label, hint, error, fieldClassName, labelClassName }} aria-describedby={description} aria-invalid={invalid}>
    {control => <Textarea {...textarea} {...control}/>}
  </Field>
}

type SwitchFieldProps = FieldProps & Omit<ComponentProps<'input'>, keyof FieldProps | 'type' | 'role' | 'checked' | 'onChange' | 'readOnly'> & {
  checked: boolean; onCheckedChange: (value: boolean) => void
}

/** Native checkbox behaviour (Tab, Space, label activation and fieldset disabled) with switch semantics. */
export function SwitchField({ id, label, hint, error, fieldClassName, labelClassName,
  'aria-describedby': description, 'aria-invalid': invalid, checked, onCheckedChange, className, ...input }: SwitchFieldProps) {
  return <Field {...{ id, label, hint, error, labelClassName }} fieldClassName={cn('flex flex-col items-start gap-1.5 space-y-0', fieldClassName)} aria-describedby={description} aria-invalid={invalid}>
    {control => <span className={cn('relative inline-flex h-11 w-12 shrink-0 align-middle sm:h-7', className)}>
      <input {...input} {...control} type="checkbox" role="switch" checked={checked}
        onChange={event => onCheckedChange(event.target.checked)}
        className="peer absolute inset-0 z-10 m-0 size-full cursor-pointer opacity-0 disabled:cursor-not-allowed"/>
      <span aria-hidden="true" className={cn(
        'absolute inset-x-0 top-1/2 h-7 -translate-y-1/2 rounded-full border border-input bg-muted transition-colors peer-checked:border-primary peer-checked:bg-primary',
        'peer-focus-visible:ring-2 peer-focus-visible:ring-ring peer-focus-visible:ring-offset-2 peer-focus-visible:ring-offset-background',
        'peer-disabled:opacity-50', control['aria-invalid'] && 'border-destructive',
      )}/>
      <span aria-hidden="true" className="pointer-events-none absolute left-1 top-1/2 size-5 -translate-y-1/2 rounded-full bg-background shadow-sm transition-transform peer-checked:translate-x-5 peer-checked:bg-primary-foreground peer-disabled:opacity-50"/>
    </span>}
  </Field>
}
