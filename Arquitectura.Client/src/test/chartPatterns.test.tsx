// @vitest-environment jsdom
import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import ChartExamples from '@/modules/laboratory/features/component-suite/ChartExamples'
import { chartFixture } from '@/modules/laboratory/features/component-suite/chartFixture'
import { setUiLocale } from '@/lib/uiText'

afterEach(() => { cleanup(); setUiLocale('es-ES') })

describe('illustrative dashboard', () => {
  it('sums integer cents and uses a weighted ratio over the entire selected fixture', () => {
    const six = chartFixture(6), three = chartFixture(3)
    expect(six.rows).toHaveLength(6)
    expect(six.totals).toEqual({ currentCents: 16_900_000, priorCents: 14_670_000, digital: 227, assisted: 110, completed: 301 })
    expect(six.count).toBe(337)
    expect(six.completionRate).toBe(301/337)
    expect(three.rows.map(row => row.month)).toEqual(['2026-04','2026-05','2026-06'])
    expect(three.totals).toEqual({ currentCents: 9_930_000, priorCents: 8_400_000, digital: 143, assisted: 55, completed: 182 })
    expect(three.count).toBe(198)
    expect(three.changeRate).toBe(15_300/84_000)
    expect(three.completionRate).toBe(182/198)
  })

  it('filters every metric and equivalent table, compares the same months and localizes the values', async () => {
    const user = userEvent.setup()
    render(<ChartExamples/>)
    expect(screen.getByText('169.000,00 €')).toBeVisible()
    const table = screen.getByRole('table', { name: 'Detalle de datos del gráfico' })
    expect(within(table).getAllByRole('row')).toHaveLength(7)
    expect(within(table).queryByRole('columnheader', {name:'Importe ilustrativo 2025'})).not.toBeInTheDocument()
    await user.selectOptions(screen.getByLabelText('Periodo de ejemplo'), '3')
    expect(screen.getByText('99.300,00 €')).toBeVisible()
    expect(within(table).getAllByRole('row')).toHaveLength(4)
    await user.click(screen.getByRole('checkbox', {name:'Comparar con el mismo periodo de 2025'}))
    expect(within(table).getByRole('columnheader', {name:'Importe ilustrativo 2025'})).toBeVisible()
    expect(screen.getByText('Variación interanual')).toBeVisible()
    await user.click(screen.getByRole('checkbox', {name:'Comparar con el mismo periodo de 2025'}))
    expect(within(table).queryByRole('columnheader', {name:'Importe ilustrativo 2025'})).not.toBeInTheDocument()
    // Locale is a reactive external store, not a reconstruction of the fixture.
    await user.click(screen.getByRole('checkbox', {name:'Comparar con el mismo periodo de 2025'}))
    render(<button onClick={() => setUiLocale('en-US')}>English</button>)
    await user.click(screen.getByRole('button', {name:'English'}))
    expect(screen.getByRole('table', {name:'Chart data details'})).toBeVisible()
    expect(screen.getByText('€99,300.00')).toBeVisible()
    expect(screen.getByRole('checkbox', {name:'Compare with the same period in 2025'})).toBeChecked()
    expect(screen.getByLabelText('Example period')).toHaveValue('3')
  })

  it('never displays stale metrics, comparison or details in simulated loading/empty/error states', async () => {
    const user = userEvent.setup()
    render(<ChartExamples/>)
    const source = screen.getByLabelText('Simular estado de datos')
    for (const state of ['loading','empty','error']) {
      await user.selectOptions(source,state)
      expect(screen.queryByRole('table')).not.toBeInTheDocument()
      expect(screen.queryByText('169.000,00 €')).not.toBeInTheDocument()
      expect(screen.getByRole(state==='error'?'alert':'status')).toBeVisible()
    }
    await user.selectOptions(source,'success')
    expect(screen.getByRole('table')).toBeVisible()
    expect(screen.getByText('169.000,00 €')).toBeVisible()
  })
})
