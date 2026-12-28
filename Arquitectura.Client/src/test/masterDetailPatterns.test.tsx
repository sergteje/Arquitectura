import { act, cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import userEvent from '@testing-library/user-event'
import { ResizablePanels } from '@/shared/ui/resizablePanels'
import { MasterDetailExamples } from '@/modules/laboratory/features/component-suite/MasterDetailExamples'
import { setUiLocale } from '@/lib/uiText'

let resize: ResizeObserverCallback
beforeEach(() => {
  vi.stubGlobal('ResizeObserver', class {
    constructor(callback: ResizeObserverCallback) { resize = callback }
    observe() {}
    disconnect() {}
  })
  setUiLocale('es-ES')
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); vi.restoreAllMocks(); setUiLocale('es-ES') })
function measure(width: number) {
  act(() => resize([{ contentRect: { width } } as ResizeObserverEntry], {} as ResizeObserver))
}

describe('master-detail patterns', () => {
  it('resizes with keyboard bounds; mobile stacks and restores the width without unmounting detail', () => {
    render(<ResizablePanels label="Resize" primaryLabel="Master" primary={<button>Record</button>} detail={<input aria-label="Detail" defaultValue="draft"/>}/>)
    expect(screen.queryByRole('separator')).not.toBeInTheDocument()
    measure(900)
    const separator = screen.getByRole('separator', { name: 'Resize' })
    expect(separator).toHaveAttribute('aria-valuenow', '45')
    expect(separator).toHaveAttribute('aria-controls', screen.getByRole('region', { name: 'Master' }).id)
    separator.focus()
    fireEvent.keyDown(separator, { key: 'End' })
    expect(separator).toHaveAttribute('aria-valuenow', '65')
    fireEvent.keyDown(separator, { key: 'ArrowRight' })
    expect(separator).toHaveAttribute('aria-valuenow', '65')
    fireEvent.keyDown(separator, { key: 'Home' })
    fireEvent.keyDown(separator, { key: 'ArrowLeft' })
    expect(separator).toHaveAttribute('aria-valuenow', '30')
    fireEvent.keyDown(separator, { key: 'ArrowRight' })
    expect(separator).toHaveAttribute('aria-valuenow', '35')
    fireEvent.change(screen.getByLabelText('Detail'), { target: { value: 'edited' } })
    measure(390)
    expect(screen.queryByRole('separator')).not.toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Master' })).toHaveFocus()
    expect(screen.getByLabelText('Detail')).toHaveValue('edited')
    measure(900)
    expect(screen.getByRole('separator')).toHaveAttribute('aria-valuenow', '35')
    expect(screen.getByLabelText('Detail')).toHaveValue('edited')
  })

  it('handles only the captured pointer, restores on cancellation and stops after lost capture', () => {
    render(<ResizablePanels label="Resize" primaryLabel="Master" primary="Records" detail="Details"/>)
    measure(824)
    const separator = screen.getByRole('separator', { name: 'Resize' })
    const container = separator.parentElement!
    vi.spyOn(container, 'getBoundingClientRect').mockReturnValue({ width: 824 } as DOMRect)
    Object.defineProperty(separator, 'setPointerCapture', { value: vi.fn() })
    Object.defineProperty(separator, 'hasPointerCapture', { value: vi.fn(() => true) })
    Object.defineProperty(separator, 'releasePointerCapture', { value: vi.fn() })
    fireEvent.pointerDown(separator, { pointerId: 7, button: 0, clientX: 100 })
    fireEvent.pointerMove(separator, { pointerId: 8, clientX: 180 })
    expect(separator).toHaveAttribute('aria-valuenow', '45')
    fireEvent.pointerMove(separator, { pointerId: 7, clientX: 180 })
    expect(separator).toHaveAttribute('aria-valuenow', '55')
    fireEvent.pointerCancel(separator, { pointerId: 7 })
    fireEvent.pointerMove(separator, { pointerId: 7, clientX: 260 })
    expect(separator).toHaveAttribute('aria-valuenow', '45')
    fireEvent.pointerDown(separator, { pointerId: 9, button: 0, clientX: 100 })
    fireEvent.pointerMove(separator, { pointerId: 9, clientX: 140 })
    fireEvent.lostPointerCapture(separator, { pointerId: 9 })
    fireEvent.pointerMove(separator, { pointerId: 9, clientX: 260 })
    expect(separator).toHaveAttribute('aria-valuenow', '50')
    fireEvent.pointerDown(separator, { pointerId: 10, button: 0, clientX: 100 })
    fireEvent.pointerMove(separator, { pointerId: 10, clientX: 180 })
    expect(separator).toHaveAttribute('aria-valuenow', '60')
    fireEvent.keyDown(separator, { key: 'Escape' })
    expect(separator).toHaveAttribute('aria-valuenow', '50')
    expect(separator.releasePointerCapture).toHaveBeenCalledWith(10)
    fireEvent.pointerDown(separator, { pointerId: 11, button: 0, clientX: 100 })
    fireEvent.pointerMove(separator, { pointerId: 11, clientX: 180 })
    measure(390)
    expect(separator.releasePointerCapture).toHaveBeenCalledWith(11)
    measure(824)
    expect(separator).toHaveAttribute('aria-valuenow', '50')
  })

  it('uses contextual route destinations, preview, permission gates and per-document state in both locales', async () => {
    const user = userEvent.setup()
    const network = vi.spyOn(globalThis, 'fetch').mockRejectedValue(new Error('Unexpected network request'))
    render(<MemoryRouter><MasterDetailExamples routes={[{ labelKey: 'nav.home', path: '/' }, { labelKey: 'suite.title', path: '/laboratory/components' }]}/></MemoryRouter>)
    const context = screen.getByRole('navigation', { name: 'Contexto del documento' })
    expect(within(context).getByRole('link', { name: 'Suite de componentes' })).toHaveAttribute('href', '/laboratory/components')
    expect(within(context).getByText('DEMO-014')).toHaveAttribute('aria-current', 'page')
    expect(screen.getByRole('button', { name: 'Aprobar' })).toBeDisabled()
    expect(screen.getByRole('article', { name: 'Vista previa del adjunto' })).toHaveTextContent('DEMO-014.txt')
    await user.click(screen.getByRole('button', { name: 'Vista previa' }))
    expect(screen.queryByRole('article')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Más acciones del documento' }))
    expect(screen.getByRole('menuitem', { name: 'Reabrir' })).toHaveAttribute('aria-disabled', 'true')
    await user.keyboard('{Escape}')
    expect(screen.getByRole('button', { name: 'Más acciones del documento' })).toHaveFocus()
    await user.click(screen.getByRole('checkbox', { name: 'Simular permiso de gestión' }))
    await user.click(screen.getByRole('button', { name: 'Aprobar' }))
    expect(screen.getByText('Aprobado')).toBeVisible()
    await user.click(screen.getByRole('button', { name: /DEMO-027/ }))
    expect(within(context).getByText('DEMO-027')).toHaveAttribute('aria-current', 'page')
    expect(screen.getByRole('article')).toHaveTextContent('DEMO-027.txt')
    expect(screen.getByText('Pendiente')).toBeVisible()
    await user.click(screen.getByRole('button', { name: /DEMO-014/ }))
    expect(screen.getByText('Aprobado')).toBeVisible()
    act(() => setUiLocale('en-US'))
    expect(screen.getByRole('article', { name: 'Attachment preview' })).toHaveTextContent('Fictional confirmation')
    expect(screen.getByRole('navigation', { name: 'Document context' })).toBeVisible()
    expect(network).not.toHaveBeenCalled()
  })
})
