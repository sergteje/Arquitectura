import { useEffect, useRef } from 'react'
import { Checkbox } from '@/components/ui/checkbox'

export interface SelectionCheckboxProps {
  checked: boolean
  indeterminate?: boolean
  onCheckedChange: (checked: boolean) => void
  ariaLabel: string
  disabled?: boolean
}

export function SelectionCheckbox({
  checked,
  indeterminate = false,
  onCheckedChange,
  ariaLabel,
  disabled = false,
}: SelectionCheckboxProps) {
  const inputRef = useRef<HTMLInputElement>(null)

  useEffect(() => {
    if (inputRef.current) {
      inputRef.current.indeterminate = indeterminate
    }
  }, [indeterminate])

  return (
    <label className="mx-auto flex size-8 cursor-pointer items-center justify-center max-sm:size-10 has-disabled:cursor-not-allowed">
      <Checkbox
        ref={inputRef}
        checked={checked}
        onCheckedChange={onCheckedChange}
        aria-label={ariaLabel}
        aria-checked={indeterminate ? 'mixed' : checked}
        disabled={disabled}
      />
    </label>
  )
}
