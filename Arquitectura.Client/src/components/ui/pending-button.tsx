import type { ComponentProps, ReactNode } from 'react'
import { Button } from './button'

type PendingButtonProps = Omit<ComponentProps<typeof Button>, 'asChild'> & {
  pending: boolean
  pendingLabel?: ReactNode
}

/** Presentational only; the submit handler still owns the in-flight/exclusion guard. */
export function PendingButton({ pending, pendingLabel, disabled, children, ...props }: PendingButtonProps) {
  return <Button {...props} aria-busy={pending} disabled={pending || disabled}>
    {pending && pendingLabel !== undefined ? pendingLabel : children}
  </Button>
}
