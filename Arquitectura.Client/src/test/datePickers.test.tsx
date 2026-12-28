import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { useState } from 'react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { WeatherForm } from '@/pages/WeatherForm'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { Calendar } from '@/components/ui/calendar'
import { DatePicker, DateRangePicker } from '@/components/ui/date-picker'
import { isDateAllowed, isRangeAllowed, monthDateRange, parseDateOnly, todayDateOnly, toDateOnly, type DateRange } from '@/shared/utils/dateOnly'
import { setUiLocale } from '@/lib/uiText'

const limits = { min: '2027-01-01', max: '2027-12-31', closed: [{ start: '2027-02-08', end: '2027-02-12' }] }
afterEach(() => { cleanup(); setUiLocale('es-ES') })

describe('Date-only calendar contract', () => {
  it('round-trips valid dates and rejects normalization or timestamps', () => {
    for (const date of ['0001-01-01', '0099-12-31', '2028-02-29', '2027-03-28', '9999-12-31']) {
      expect(toDateOnly(parseDateOnly(date)!)).toBe(date)
    }
    for (const date of ['0000-01-01', '2027-02-29', '2027-13-01', '2027-01-00', '2027-1-01', '2027-02-01T00:00:00Z', '']) {
      expect(parseDateOnly(date)).toBeUndefined()
    }
  })
  it('keeps local midnight and DST day identity; month presets include leap days', () => {
    expect(todayDateOnly(new Date(2027, 2, 28, 0, 0))).toBe('2027-03-28')
    expect(todayDateOnly(new Date(2027, 2, 28, 23, 59))).toBe('2027-03-28')
    expect(monthDateRange('2028-02-13')).toEqual({ start: '2028-02-01', end: '2028-02-29' })
    expect(monthDateRange('2027-12-31')).toEqual({ start: '2027-12-01', end: '2027-12-31' })
  })
  it('preserves Weather creation default as the backend UTC day, even at local midnight boundaries', () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    try {
      vi.setSystemTime(new Date('2027-01-01T00:30:00Z'))
      render(<QueryClientProvider client={new QueryClient()}>
        <WeatherForm onCancel={vi.fn()} onSuccess={vi.fn()} onStatusChange={vi.fn()}/>
      </QueryClientProvider>)
      expect(screen.getByLabelText('Fecha')).toHaveValue('2027-01-01')
    } finally { vi.useRealTimers() }
  })
  it('checks caller fiscal restrictions and inclusive closed periods without date arithmetic', () => {
    expect(isDateAllowed('2027-02-07', limits)).toBe(true)
    expect(isDateAllowed('2027-02-08', limits)).toBe(false)
    expect(isDateAllowed('2027-02-12', limits)).toBe(false)
    expect(isDateAllowed('2028-01-01', limits)).toBe(false)
    expect(isRangeAllowed({ start: '2027-02-07', end: '2027-02-13' }, limits)).toBe(false)
    expect(isRangeAllowed({ start: '2027-02-15', end: '2027-02-14' }, limits)).toBe(false)
    expect(isRangeAllowed({ start: '2027-02-15', end: '2027-02-15' }, limits)).toBe(true)
  })
  it('uses a localized calendar, enforces blocked dates, and emits exact selected date', () => {
    const select = vi.fn()
    render(<Calendar mode="single" value="2027-02-05" onValueChange={select} limits={limits}/>)
    expect(screen.getByRole('combobox', { name: 'Mes' })).toBeVisible()
    expect(screen.getByRole('combobox', { name: 'Año' })).toHaveValue('2027')
    const closed = screen.getByRole('button', { name: /, 8 de febrero de 2027/ })
    expect(closed).toBeDisabled()
    fireEvent.click(closed)
    expect(select).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole('button', { name: /, 7 de febrero de 2027/ }))
    expect(select).toHaveBeenLastCalledWith('2027-02-07')
  })
  it('supports date entry, form serialization, closed-day errors, calendar selection and clearing', async () => {
    function Example() {
      const [date, setDate] = useState('2027-02-08')
      return <form aria-label="Example"><label htmlFor="date">Date</label><DatePicker id="date" name="date" value={date} onValueChange={setDate} limits={limits}/></form>
    }
    render(<Example/>)
    const input = screen.getByLabelText('Date')
    expect(input).toHaveAttribute('aria-invalid', 'true')
    expect(input).toHaveAccessibleDescription('La fecha no está disponible.')
    fireEvent.change(input, { target: { value: '2027-02-07' } })
    expect(input).toHaveAttribute('aria-invalid', 'false')
    expect(new FormData(screen.getByRole('form') as HTMLFormElement).get('date')).toBe('2027-02-07')
    const trigger = screen.getByRole('button', { name: 'Abrir calendario' })
    trigger.focus()
    fireEvent.click(trigger)
    const modal = screen.getByRole('dialog')
    const currentDay = await within(modal).findByRole('button', { name: /, 7 de febrero de 2027/ })
    await waitFor(() => expect(currentDay).toHaveFocus())
    fireEvent.click(await within(modal).findByRole('button', { name: /14 de febrero de 2027/ }))
    expect(input).toHaveValue('2027-02-14')
    await waitFor(() => expect(trigger).toHaveFocus())
    fireEvent.click(screen.getByRole('button', { name: 'Abrir calendario' }))
    fireEvent.click(screen.getByRole('button', { name: 'Limpiar' }))
    expect(input).toHaveValue('')
  })
  it('localizes English calendar controls, validates range drafts and disables invalid presets', async () => {
    setUiLocale('en-US')
    function Example() {
      const [range, setRange] = useState<DateRange>({ start: '2027-02-01', end: '2027-02-15' })
      return <DateRangePicker value={range} onValueChange={setRange} limits={limits} presets={[
        { label: 'Blocked February', value: { start: '2027-02-01', end: '2027-02-28' } },
        { label: 'March', value: { start: '2027-03-01', end: '2027-03-31' } },
      ]}/>
    }
    render(<Example/>)
    expect(screen.getByLabelText('From')).toHaveAttribute('aria-invalid', 'true')
    fireEvent.click(screen.getByRole('button', { name: 'Select date range' }))
    const modal = screen.getByRole('dialog')
    expect(await within(modal).findByRole('combobox', { name: 'Month' })).toBeVisible()
    expect(within(modal).getByRole('button', { name: 'Blocked February' })).toBeDisabled()
    fireEvent.click(within(modal).getByRole('button', { name: 'March' }))
    expect(screen.getByLabelText('From')).toHaveValue('2027-03-01')
    expect(screen.getByLabelText('To')).toHaveValue('2027-03-31')
    expect(screen.getByLabelText('From')).toHaveAttribute('aria-invalid', 'false')
  })
  it('never forms a range across a closed fiscal period by calendar clicks', () => {
    function Example() {
      const [range, setRange] = useState<DateRange>({ start: '2027-02-01', end: '2027-02-03' })
      return <><Calendar mode="range" value={range} onValueChange={setRange} limits={limits}/><output aria-label="Selected range">{range.start}/{range.end}</output></>
    }
    render(<Example/>)
    const day = (number: number) => screen.getByRole('button', { name: new RegExp(`, ${number} de febrero de 2027`) })
    fireEvent.click(day(5))
    fireEvent.click(day(15))
    expect(screen.getByRole('status', { name: 'Selected range' })).toHaveTextContent('2027-02-15/')
    fireEvent.click(day(18))
    expect(screen.getByRole('status', { name: 'Selected range' })).toHaveTextContent('2027-02-15/2027-02-18')
  })
  it('does not open a calendar for a disabled or read-only control', () => {
    const change = vi.fn()
    render(<><DatePicker aria-label="Locked date" value="2027-03-01" onValueChange={change} readOnly calendarLabel="Locked calendar"/>
      <DatePicker aria-label="Disabled date" value="2027-03-01" onValueChange={change} disabled calendarLabel="Disabled calendar"/>
      <DatePicker aria-label="Loading date" value="" onValueChange={change} loading calendarLabel="Loading calendar"/></>)
    expect(screen.getByLabelText('Locked date')).toHaveAttribute('readonly')
    expect(screen.getByLabelText('Disabled date')).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Locked calendar' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Disabled calendar' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Loading calendar' })).toBeDisabled()
    expect(screen.getByRole('status')).toHaveTextContent('Cargando disponibilidad')
  })
})
