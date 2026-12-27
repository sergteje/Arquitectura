import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import {
  BooleanRenderer,
  CurrencyRenderer,
  DateRenderer,
  DateTimeRenderer,
  EnumRenderer,
  NumberRenderer,
  RendererRegistry,
  StatusRenderer,
  TextRenderer,
  createRendererRegistry,
  defaultRendererRegistry,
} from '@/components/data-grid/renderers'
import type { GridColumnDefinition, GridRendererProps } from '@/components/data-grid'
import type { GridRenderer } from '@/components/data-grid/renderers'

function column(overrides: Partial<GridColumnDefinition> = {}): GridColumnDefinition {
  return {
    key: 'Value',
    title: 'Value',
    description: null,
    dataType: 'string',
    renderer: 'text',
    format: null,
    defaultVisible: true,
    order: 1,
    width: null,
    minWidth: null,
    maxWidth: null,
    alignment: null,
    sortable: false,
    filterable: false,
    searchable: false,
    resizable: true,
    reorderable: true,
    pinnable: true,
    alwaysVisible: false,
    filterType: null,
    allowedOperators: [],
    defaultValue: null,
    metadata: null,
    ...overrides,
  }
}

function props(value: unknown, overrides: Partial<GridRendererProps> = {}): GridRendererProps {
  return {
    value,
    row: { Value: value },
    column: column(),
    ...overrides,
  }
}

describe('renderer registry', () => {
  it('resolves built-in renderers, falls back to text and allows overrides', () => {
    const registry = createRendererRegistry()
    expect(registry.has('status')).toBe(true)
    expect(registry.resolve('status')).toBe(defaultRendererRegistry.resolve('status'))
    expect(registry.resolve('does-not-exist')).toBe(registry.resolve('text'))

    const Custom: GridRenderer = () => <span>custom</span>
    const overridden = createRendererRegistry({ text: Custom })
    expect(overridden.resolve('text')).toBe(Custom)
    expect(defaultRendererRegistry.resolve('text')).not.toBe(Custom)

    const empty = new RendererRegistry()
    expect(empty.resolve('text')).toBeDefined()
    empty.register(' Custom ', Custom)
    expect(empty.has('custom')).toBe(true)
    expect(empty.list()).toEqual(['custom'])
    expect(empty.unregister('custom')).toBe(true)
    expect(() => empty.register(' ', Custom)).toThrow('Renderer id is required')
  })

  it('renders built-in renderers with formatting and metadata', () => {
    const { rerender } = render(<TextRenderer {...props(42)} />)
    expect(screen.getByText('42')).toBeInTheDocument()

    rerender(<NumberRenderer {...props(1234.5)} />)
    expect(screen.getByText(/1234[.,]5|1[.,]234[.,]5/)).toBeInTheDocument()

    rerender(<CurrencyRenderer {...props(12.5, { column: column({ format: 'USD' }) })} />)
    expect(screen.getByText(/12[.,]50/)).toBeInTheDocument()

    rerender(<DateRenderer {...props('2026-12-20T00:00:00Z')} />)
    expect(screen.getByText(/2026/)).toBeInTheDocument()

    rerender(<DateTimeRenderer {...props('2026-12-20T15:30:00Z')} />)
    expect(screen.getByText(/2026/)).toBeInTheDocument()

    rerender(<BooleanRenderer {...props(true)} />)
    expect(screen.getByText('Sí')).toBeInTheDocument()
    rerender(<BooleanRenderer {...props(false)} />)
    expect(screen.getByText('No')).toBeInTheDocument()

    rerender(
      <StatusRenderer
        {...props('active', {
          column: column({ dataType: 'status', metadata: { variants: { active: 'success' } } }),
        })}
      />,
    )
    const status = screen.getByText('active')
    expect(status).toHaveAttribute('data-status-variant', 'success')
    expect(status).toHaveClass('bg-success-muted', 'text-success')

    rerender(<StatusRenderer {...props('active', { column: column({
      dataType: 'status',
      metadata: { variants: { active: 'success' }, options: [{ value: 'active', label: 'Activo' }] },
    }) })} />)
    const localized = screen.getByText('Activo')
    expect(localized).toHaveAttribute('data-status-variant', 'success')
    expect(screen.queryByText('active')).not.toBeInTheDocument()

    rerender(
      <StatusRenderer
        {...props('other', {
          column: column({ dataType: 'status', metadata: { variants: { active: 'success' } } }),
        })}
      />,
    )
    expect(screen.getByText('other')).toHaveAttribute('data-status-variant', 'secondary')

    rerender(
      <EnumRenderer
        {...props('warm', {
          column: column({
            dataType: 'enum',
            metadata: { options: [{ value: 'warm', label: 'Warm day' }] },
          }),
        })}
      />,
    )
    expect(screen.getByText('Warm day')).toBeInTheDocument()
  })
})
