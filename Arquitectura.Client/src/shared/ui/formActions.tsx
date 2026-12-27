import type { ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import { DialogFooter } from '@/components/ui/dialog'
import { PendingButton } from '@/components/ui/pending-button'

interface Props {
  secondaryLabel: string
  onSecondary: () => void
  secondaryDisabled?: boolean
  primary?: { label: ReactNode; pending: boolean; disabled?: boolean }
  primaryFirst?: boolean
}

/** Layout only: native form submission, guards and dirty state stay in the feature. */
export function FormActions({ secondaryLabel, onSecondary, secondaryDisabled, primary, primaryFirst }: Props) {
  const secondary = <Button type="button" variant="outline" onClick={onSecondary} disabled={secondaryDisabled}>{secondaryLabel}</Button>
  const submit = primary && <PendingButton type="submit" pending={primary.pending} disabled={primary.disabled}>{primary.label}</PendingButton>
  return <DialogFooter className="border-t pt-4">{primaryFirst ? <>{submit}{secondary}</> : <>{secondary}{submit}</>}</DialogFooter>
}
