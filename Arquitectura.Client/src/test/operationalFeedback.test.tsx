import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { InlineFeedback, OperationalPanel, StatusBadge } from '@/shared/ui/operationalFeedback'

describe('shared operational primitives', () => {
  it('keeps badge labels and feedback announcement roles distinct', () => {
    render(<><StatusBadge tone="warning">Revisión</StatusBadge>
      <InlineFeedback tone="warning" role="alert">No confirmado</InlineFeedback>
      <InlineFeedback tone="success" role="status" className="py-3">Guardado</InlineFeedback></>)
    expect(screen.getByText('Revisión')).toHaveAttribute('data-status-tone', 'warning')
    expect(screen.getByText('Revisión')).not.toHaveAttribute('role')
    expect(screen.getByRole('alert')).toHaveAttribute('data-feedback-tone', 'warning')
    expect(screen.getByRole('status')).toHaveAttribute('data-feedback-tone', 'success')
    expect(screen.getByRole('status')).toHaveClass('py-3')
  })
  it('changes only panel spacing while retaining labelled content', () => {
    const { rerender } = render(<OperationalPanel aria-label="Actividad"><button>Acción</button></OperationalPanel>)
    const panel = screen.getByRole('region', { name: 'Actividad' })
    expect(panel).toHaveClass('space-y-4')
    const button = within(panel).getByRole('button')
    button.focus()
    rerender(<OperationalPanel aria-label="Actividad" density="compact"><button>Acción</button></OperationalPanel>)
    expect(panel).toHaveClass('space-y-3')
    expect(panel).not.toHaveClass('space-y-4')
    expect(button).toHaveFocus()
  })
})
