import { act, cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useRef, useState } from 'react'
import { afterEach, describe, expect, it } from 'vitest'
import { DocumentLineEditor } from '@/shared/components/document-lines/DocumentLineEditor'
import { checkDocument, checkDocumentLine, parseDocumentTsv, type DocumentLine, type DocumentLineValues } from '@/shared/components/document-lines/documentLineModel'
import { setUiLocale } from '@/lib/uiText'

const row = (changes: Partial<DocumentLineValues> = {}): DocumentLineValues => ({
  description: 'DEMO', quantity: '1', price: '2,50', discount: '', ...changes,
})
const initial: DocumentLine[] = [{ id: 'one', ...row() }, { id: 'two', ...row({ description: 'DEMO-2' }) }]
afterEach(() => { cleanup();setUiLocale('es-ES') })

describe('exact local document line contracts', () => {
  it('uses one half-up cent rounding after discount, then sums rounded rows', () => {
    const half = row({ quantity: '0,5', price: '0.01' })
    expect(checkDocumentLine(half).minor).toBe(1n)
    expect(checkDocumentLine(row({ quantity: '1,5', discount: '10' })).minor).toBe(338n)
    expect(checkDocumentLine(row({ quantity: '1', price: '90071992547409.93' })).minor).toBe(9007199254740993n)
    expect(checkDocumentLine(row({ price: '0,01', discount: '50.00' })).minor).toBe(1n)
    expect(checkDocumentLine(row({ discount: '100' })).minor).toBe(0n)
    expect(checkDocument([half, half]).minor).toBe(2n)
    expect(checkDocument([row({ price: '92233720368547758,07' }), row({ price: '0,01' })])).toMatchObject({ minor: null, overflow: true })
    expect(checkDocumentLine(row({ quantity: '2', price: '92233720368547758,07' }))).toMatchObject({ minor: null, overflow: true })
  })
  it('reports individual invalid drafts and rejects bounds without silently rounding inputs', () => {
    expect(checkDocumentLine(row({ description: ' ', quantity: '0', price: '1.001', discount: '100,01' })).invalid)
      .toEqual(['description','quantity','price','discount'])
    for (const quantity of ['1,', '1.0001', '1.000,2', '-1', '=1+2']) expect(checkDocumentLine(row({ quantity })).minor).toBeNull()
    expect(checkDocumentLine(row({ discount: '-1' })).minor).toBeNull()
    expect(checkDocument([]).minor).toBeNull()
    expect(checkDocument(Array.from({ length: 51 }, () => row())).minor).toBeNull()
    expect(checkDocument(Array.from({ length: 50 }, () => row())).minor).toBe(12500n)
  })
  it('parses only complete bounded TSV rows, never evaluates formula-like text or drops invalid rows', () => {
    expect(parseDocumentTsv('=literal\t1,5\t2.50\t10\r\nDEMO\t1\t1\r\n', 2)).toEqual([
      { description: '=literal', quantity: '1,5', price: '2.50', discount: '10' },
      { description: 'DEMO', quantity: '1', price: '1', discount: '' },
    ])
    for (const bad of ['A\t1', 'A\t1\t=2+2', 'A\t1\t2\t101', 'A\t1\t2\nBad\t0\t1', 'A\rB\t1\t1']) {
      expect(parseDocumentTsv(bad, 2)).toBeNull()
    }
    expect(parseDocumentTsv('A\t1\t2\n', 1)).toEqual([{ description: 'A', quantity: '1', price: '2', discount: '' }])
    expect(parseDocumentTsv('A\t1\t2\nB\t1\t2', 1)).toBeNull()
    expect(parseDocumentTsv('A\t1\t2', 0)).toBeNull()
    expect(parseDocumentTsv('x'.repeat(25001), 50)).toBeNull()
  })
})

function Fixture({ writable = true }: { writable?: boolean }) {
  const [lines, setLines] = useState(initial)
  const sequence = useRef(0)
  return <DocumentLineEditor lines={lines} writable={writable} onLines={setLines} createId={() => 'new-' + (++sequence.current)}/>
}

describe('document line editor', () => {
  it('keeps stable IDs across duplicate/remove and uses native Tab/caret plus explicit vertical shortcuts', async () => {
    const user = userEvent.setup()
    const { container } = render(<Fixture/>)
    const quantity = screen.getByLabelText('Cantidad línea 1')
    const second = screen.getByLabelText('Cantidad línea 2')
    await user.clear(quantity);await user.type(quantity, '1,5')
    expect(quantity).toHaveValue('1,5')
    await user.keyboard('{ArrowLeft}')
    expect(quantity).toHaveFocus()
    await user.keyboard('{Enter}')
    await waitFor(() => expect(second).toHaveFocus())
    await user.keyboard('{Alt>}{ArrowUp}{/Alt}')
    await waitFor(() => expect(quantity).toHaveFocus())
    await user.tab()
    expect(screen.getByLabelText('Precio EUR línea 1')).toHaveFocus()
    await user.click(screen.getByRole('button', { name: 'Duplicar línea 1' }))
    const ids = () => [...container.querySelectorAll('[data-line-id]')].map(node => node.getAttribute('data-line-id'))
    expect(ids()).toEqual(['one','new-1','two'])
    expect(screen.getByLabelText('Cantidad línea 2')).toHaveValue('1,5')
    await user.click(screen.getByRole('button', { name: 'Eliminar línea 2' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Cancelar' }))
    expect(ids()).toEqual(['one','new-1','two'])
    await user.click(screen.getByRole('button', { name: 'Eliminar línea 2' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Eliminar línea' }))
    expect(ids()).toEqual(['one','two'])
    expect(screen.getByLabelText('Cantidad línea 1')).toHaveValue('1,5')
  })

  it('adds at the end with Enter and removes an empty draft without a destructive confirmation', async () => {
    const user = userEvent.setup()
    render(<Fixture/>)
    const last = screen.getByLabelText('Artículo línea 2')
    await user.click(last)
    await user.keyboard('{Enter}')
    const added = screen.getByLabelText('Artículo línea 3')
    await waitFor(() => expect(added).toHaveFocus())
    expect(added).toHaveValue('')
    expect(added).toHaveAttribute('aria-invalid','true')
    await user.click(screen.getByRole('button',{name:'Eliminar línea 3'}))
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Artículo línea 3')).not.toBeInTheDocument()
    await waitFor(() => expect(last).toHaveFocus())
  })

  it('previews TSV atomically, translates without losing draft, and exposes read-only state', async () => {
    const user = userEvent.setup()
    const view = render(<Fixture/>)
    await user.click(screen.getByRole('button',{name:'Pegar TSV'}))
    const paste = screen.getByLabelText('Texto separado por tabuladores')
    await user.click(paste);await user.paste('A\t1\t=2+2')
    await user.click(screen.getByRole('button',{name:'Previsualizar pegado'}))
    expect(screen.getByText(/No se puede pegar/)).toBeVisible()
    await user.clear(paste);await user.paste('New item\t1,5\t2,50\t10')
    await user.click(screen.getByRole('button',{name:'Previsualizar pegado'}))
    expect(screen.queryByLabelText('Artículo línea 3')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button',{name:'Añadir 1 líneas de la vista previa'}))
    expect(screen.getByLabelText('Artículo línea 3')).toHaveValue('New item')
    expect(screen.getByLabelText('Total del documento')).toHaveTextContent('8,38 EUR')
    act(() => setUiLocale('en-US'))
    expect(screen.getByLabelText('Quantity line 3')).toHaveValue('1,5')
    expect(screen.getByLabelText('Document total')).toHaveTextContent('8.38 EUR')
    view.rerender(<Fixture writable={false}/>)
    expect(screen.getByLabelText('Quantity line 3')).toHaveAttribute('readonly')
    expect(screen.queryByRole('button',{name:'Add line'})).not.toBeInTheDocument()
    expect(screen.queryByRole('button',{name:'Remove line 3'})).not.toBeInTheDocument()
  })
})
