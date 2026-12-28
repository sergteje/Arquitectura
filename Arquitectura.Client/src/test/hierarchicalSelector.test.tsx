import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { HierarchicalSelector, type HierarchyNode } from '@/shared/ui/hierarchicalSelector'
import { setUiLocale, t } from '@/lib/uiText'

const nodes: HierarchyNode[] = [
  { id: 'assets', label: 'Activo', children: [
    { id: 'cash', label: 'Tesorería', selectable: true, children: [
      { id: '9007199254740993', label: 'Café' },
      { id: '9007199254740995', label: 'Banco' },
    ] },
    { id: 'blocked', label: 'Bloqueada', disabled: true, children: [{ id: 'child', label: 'Hijo bloqueado' }] },
  ] },
]
function Controlled({ multiple = false }: { multiple?: boolean }) {
  const [values, setValues] = useState<string[]>([])
  return <HierarchicalSelector label="Cuenta" nodes={nodes} selectedIds={values} onSelectionChange={setValues} multiple={multiple}/>
}
beforeEach(() => setUiLocale('es-ES'))
afterEach(() => { cleanup(); setUiLocale('es-ES') })

describe('hierarchical selector', () => {
  it('navigates and selects by keyboard without coercing IDs', () => {
    render(<Controlled/>)
    const search = screen.getByRole('searchbox', { name: 'Cuenta' })
    const tree = screen.getByRole('tree', { name: 'Cuenta' })
    const root = screen.getByRole('treeitem', { name: 'Activo' })
    expect(root).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByRole('treeitem', { name: 'Café' })).not.toBeInTheDocument()
    fireEvent.keyDown(search, { key: 'ArrowDown' })
    expect(tree).toHaveFocus()
    expect(tree).toHaveAttribute('aria-activedescendant', root.id)
    fireEvent.keyDown(tree, { key: 'ArrowRight' })
    expect(root).toHaveAttribute('aria-expanded', 'true')
    fireEvent.keyDown(tree, { key: 'ArrowDown' })
    fireEvent.keyDown(tree, { key: 'ArrowRight' })
    fireEvent.keyDown(tree, { key: 'ArrowDown' })
    const leaf = screen.getByRole('treeitem', { name: 'Café' })
    expect(leaf).toHaveAttribute('aria-level', '3')
    expect(tree).toHaveAttribute('aria-activedescendant', leaf.id)
    fireEvent.keyDown(tree, { key: 'Enter' })
    expect(leaf).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('status')).toHaveTextContent('Activo / Tesorería / Café (9007199254740993)')
    fireEvent.keyDown(tree, { key: 'ArrowLeft' })
    fireEvent.keyDown(tree, { key: 'ArrowLeft' })
    expect(leaf).not.toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('9007199254740993')
  })
  it('filters by diacritics and full IDs, keeps selection, and restores search focus', () => {
    render(<Controlled/>)
    const search = screen.getByRole('searchbox')
    fireEvent.change(search, { target: { value: 'cafe' } })
    const tree = screen.getByRole('tree')
    const leaf = screen.getByRole('treeitem', { name: 'Café' })
    expect(within(tree).getAllByRole('treeitem')).toHaveLength(3)
    fireEvent.click(leaf)
    expect(leaf).toHaveAttribute('aria-selected', 'true')
    fireEvent.change(search, { target: { value: '9007199254740995' } })
    expect(screen.queryByRole('treeitem', { name: 'Café' })).not.toBeInTheDocument()
    expect(screen.getByRole('treeitem', { name: 'Banco' })).toBeVisible()
    expect(screen.getByRole('status')).toHaveTextContent('9007199254740993')
    fireEvent.keyDown(search, { key: 'ArrowDown' })
    expect(tree).toHaveFocus()
    fireEvent.keyDown(tree, { key: 'Escape' })
    expect(search).toHaveFocus()
    fireEvent.change(search, { target: { value: '' } })
    expect(within(tree).getAllByRole('treeitem')).toHaveLength(1)
  })
  it('supports independent multi-selection of branch and leaf with explicit clearing', () => {
    render(<Controlled multiple/>)
    const tree = screen.getByRole('tree')
    expect(tree).toHaveAttribute('aria-multiselectable', 'true')
    fireEvent.click(screen.getByRole('treeitem', { name: 'Activo' }))
    const branch = screen.getByRole('treeitem', { name: 'Tesorería' })
    fireEvent.click(branch)
    expect(branch).toHaveAttribute('aria-selected', 'true')
    fireEvent.keyDown(tree, { key: 'ArrowRight' })
    const leaf = screen.getByRole('treeitem', { name: 'Café' })
    expect(leaf).toHaveAttribute('aria-selected', 'false')
    fireEvent.keyDown(tree, { key: 'ArrowDown' })
    fireEvent.keyDown(tree, { key: ' ' })
    expect(leaf).toHaveAttribute('aria-selected', 'true')
    expect(within(screen.getByRole('status')).getAllByRole('listitem')).toHaveLength(2)
    fireEvent.click(screen.getByRole('button', { name: t('hierarchy.clear') }))
    expect(leaf).toHaveAttribute('aria-selected', 'false')
  })
  it('refuses disabled descendants, read-only mutations and all disabled interactions', () => {
    const change = vi.fn()
    const view = (readOnly = false, disabled = false) => <HierarchicalSelector label="Cuenta" nodes={nodes}
      selectedIds={['9007199254740993']} onSelectionChange={change} readOnly={readOnly} disabled={disabled}/>
    const { rerender } = render(view())
    const search = screen.getByRole('searchbox')
    fireEvent.change(search, { target: { value: 'child' } })
    const child = screen.getByRole('treeitem', { name: 'Hijo bloqueado' })
    expect(child).toHaveAttribute('aria-disabled', 'true')
    fireEvent.click(child)
    fireEvent.keyDown(screen.getByRole('tree'), { key: 'Enter' })
    expect(change).not.toHaveBeenCalled()
    rerender(view(true))
    fireEvent.change(search, { target: { value: 'Banco' } })
    fireEvent.click(screen.getByRole('treeitem', { name: 'Banco' }))
    expect(screen.getByRole('tree')).toHaveAttribute('aria-readonly', 'true')
    expect(screen.getByRole('button', { name: t('hierarchy.clear') })).toBeDisabled()
    rerender(view(false, true))
    expect(search).toBeDisabled()
    expect(screen.getByRole('tree')).toHaveAttribute('aria-disabled', 'true')
    fireEvent.click(screen.getByRole('treeitem', { name: 'Banco' }))
    expect(change).not.toHaveBeenCalled()
  })
  it('fails closed on duplicate IDs, blank IDs, >500 nodes and >12 levels', () => {
    const repeated = [{ id: 'same', label: 'A' }, { id: 'same', label: 'B' }]
    const tooMany = Array.from({ length: 501 }, (_, i) => ({ id: String(i), label: String(i) }))
    let nested: HierarchyNode = { id: 'last', label: 'Último' }
    for (let i = 0; i < 12; i++) nested = { id: String(i), label: String(i), children: [nested] }
    for (const bad of [repeated, tooMany, [nested], [{ id: ' ', label: 'A' }]]) {
      const { unmount } = render(<HierarchicalSelector label="Cuenta" nodes={bad} selectedIds={[]} onSelectionChange={vi.fn()}/>)
      expect(screen.getByRole('alert')).toHaveTextContent(t('hierarchy.invalid'))
      expect(screen.queryByRole('tree')).not.toBeInTheDocument()
      unmount()
    }
  })
  it('does not silently discard unavailable selection, and localizes states', () => {
    const change = vi.fn()
    const view = (status: 'ready' | 'loading' | 'error' = 'ready') => <HierarchicalSelector label="Cuenta" nodes={nodes} selectedIds={['missing']} onSelectionChange={change} status={status}/>
    const { rerender } = render(view())
    expect(screen.getByRole('alert')).toHaveTextContent(t('hierarchy.invalidSelection'))
    fireEvent.change(screen.getByRole('searchbox'), { target: { value: 'Banco' } })
    fireEvent.click(screen.getByRole('treeitem', { name: 'Banco' }))
    expect(change).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole('button', { name: t('hierarchy.clear') }))
    expect(change).toHaveBeenCalledExactlyOnceWith([])
    rerender(view('loading'))
    expect(screen.getByRole('status')).toHaveTextContent(t('lookup.loading'))
    setUiLocale('en-US')
    rerender(view('error'))
    expect(screen.getByRole('alert')).toHaveTextContent(t('lookup.failed'))
    expect(screen.queryByRole('tree')).not.toBeInTheDocument()
  })
})
