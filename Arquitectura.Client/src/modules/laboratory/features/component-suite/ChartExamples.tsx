import { useId, useState } from 'react'
import { Activity, CircleCheck, Euro, Layers } from 'lucide-react'
import { Area, AreaChart, Bar, BarChart, CartesianGrid, Cell, Line, LineChart, Pie, PieChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { StatsGrid } from '@/components/common/StatsGrid'
import { SelectField } from '@/components/ui/fields'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { ChartCard } from '@/shared/ui/chartCard'
import { t, useUiLocale } from '@/lib/uiText'
import { useTheme } from '@/lib/theme'
import { chartFixture, type ChartPeriod, type ChartState } from './chartFixture'

const primary = 'var(--color-primary)', secondary = 'var(--color-info)'
const chartAxis = { fill: 'var(--color-muted-foreground)', fontSize: 11 }
const chartTooltip = { backgroundColor: 'var(--color-popover)', color: 'var(--color-popover-foreground)', borderColor: 'var(--color-border)', borderRadius: '0.5rem' }
const chartMargin = { left: 0, right: 12, top: 8, bottom: 0 }
const grid = <CartesianGrid stroke="var(--color-border)" vertical={false}/>
const tooltipStyle = {
  contentStyle: { ...chartTooltip, whiteSpace: 'normal', overflowWrap: 'anywhere', fontSize: '0.875rem' } as const,
  // Reserve the widest Y axis and right chart margin so the tooltip fits the plot view box.
  wrapperStyle: { maxWidth: 'calc(100% - 84px)' }, isAnimationActive: false,
  labelStyle: {color: 'var(--color-foreground)'}, itemStyle: {color: 'var(--color-foreground)'},
}

export default function ChartExamples() {
  const locale = useUiLocale(), { resolvedTheme } = useTheme()
  const detailId = useId()
  const [period, setPeriod] = useState<ChartPeriod>(6)
  const [compare, setCompare] = useState(false)
  const [sourceState, setSourceState] = useState<ChartState>('success')
  const { rows, totals, count, completionRate, changeRate } = chartFixture(period)
  const currency = new Intl.NumberFormat(locale, { style: 'currency', currency: 'EUR', maximumFractionDigits: 2 })
  const compact = new Intl.NumberFormat(locale, { notation: 'compact', maximumFractionDigits: 1 })
  const number = new Intl.NumberFormat(locale)
  const percent = new Intl.NumberFormat(locale, { style: 'percent', maximumFractionDigits: 1 })
  const date = new Intl.DateTimeFormat(locale, { month: 'short', year: '2-digit', timeZone: 'UTC' })
  const monthLabel = (month: string) => date.format(new Date(`${month}-01T00:00:00Z`))
  const chartData = rows.map(row => ({ ...row, month: monthLabel(row.month), current: row.currentCents / 100, prior: row.priorCents / 100 }))
  const composition = [{ name: t('suite.chartDigital'), value: totals.digital, fill: primary }, { name: t('suite.chartAssisted'), value: totals.assisted, fill: secondary }]
  const currentLabel = t('suite.chartCurrent'), priorLabel = t('suite.chartPrior'), countLabel = t('suite.chartVolume'), completionLabel = t('suite.chartCompletion')
  const mix = [{ label: t('suite.chartDigital'), color: primary }, { label: t('suite.chartAssisted'), color: secondary }]
  const one = (label: string) => [{ label, color: primary }]
  const common = { detailId, detailLabel: t('suite.chartViewDetail') }

  return <div className="min-w-0 space-y-4">
    <div className="rounded-lg border border-info bg-info-muted p-3 text-sm text-info">{t('suite.chartSynthetic')}</div>
    <div className="grid min-w-0 gap-3 rounded-lg border p-4 sm:grid-cols-2 lg:grid-cols-3 lg:items-end">
      <SelectField label={t('suite.chartPeriod')} value={String(period)} onChange={event => setPeriod(event.target.value === '3' ? 3 : 6)}>
        <option value="3">{t('suite.chartPeriod3')}</option><option value="6">{t('suite.chartPeriod6')}</option>
      </SelectField>
      <SelectField label={t('suite.chartScenario')} value={sourceState} onChange={event => setSourceState(event.target.value as ChartState)}>
        <option value="success">{t('suite.chartSuccess')}</option><option value="loading">{t('suite.chartLoading')}</option><option value="empty">{t('suite.chartEmpty')}</option><option value="error">{t('suite.chartError')}</option>
      </SelectField>
      <label className="flex min-h-11 items-center gap-2 text-sm"><input type="checkbox" checked={compare} onChange={event => setCompare(event.target.checked)}/>{t('suite.chartCompare')}</label>
    </div>
    {sourceState === 'loading' && <p role="status" aria-busy="true" className="rounded-lg border bg-muted p-4 text-sm">{t('suite.chartLoading')}</p>}
    {sourceState === 'empty' && <p role="status" className="rounded-lg border bg-muted p-4 text-sm">{t('suite.chartEmpty')}</p>}
    {sourceState === 'error' && <p role="alert" className="rounded-lg border bg-destructive-muted p-4 text-sm text-destructive">{t('suite.chartError')}</p>}
    {sourceState === 'success' && <>
      <StatsGrid isDark={resolvedTheme === 'dark'} stats={[
        {title: currentLabel, value: currency.format(totals.currentCents / 100), icon: Euro},
        {title: countLabel, value: number.format(count), icon: Layers},
        {title: completionLabel, value: percent.format(completionRate), icon: CircleCheck},
        {title: compare ? t('suite.chartChange') : t('suite.chartCompleted'), value: compare ? percent.format(changeRate) : number.format(totals.completed), icon: Activity},
      ]}/>
      <div className="grid min-w-0 gap-4 lg:grid-cols-2">
        <ChartCard {...common} title={t('suite.chartArea')} summary={t('suite.chartAreaSummary')} series={[...one(currentLabel), ...(compare ? [{label:priorLabel,color:secondary,dashed:true}] : [])]}>
          <ResponsiveContainer width="100%" height="100%"><AreaChart data={chartData} margin={chartMargin} accessibilityLayer title={t('suite.chartArea')}>
            {grid}<XAxis dataKey="month" tick={chartAxis} tickLine={false}/><YAxis tick={chartAxis} tickFormatter={value => compact.format(Number(value))} width={68}/>
            <Tooltip {...tooltipStyle} formatter={value => currency.format(Number(value))}/>
            <Area type="monotone" dataKey="current" name={currentLabel} stroke={primary} fill={primary} fillOpacity={0.12} strokeWidth={2} isAnimationActive={false}/>
            {compare && <Area type="monotone" dataKey="prior" name={priorLabel} stroke={secondary} strokeDasharray="5 4" fill="none" strokeWidth={2} isAnimationActive={false}/>}
          </AreaChart></ResponsiveContainer>
        </ChartCard>
        <ChartCard {...common} title={t('suite.chartLine')} summary={t('suite.chartLineSummary')} series={one(completionLabel)}>
          <ResponsiveContainer width="100%" height="100%"><LineChart data={chartData} margin={chartMargin} accessibilityLayer title={t('suite.chartLine')}>
            {grid}<XAxis dataKey="month" tick={chartAxis} tickLine={false}/><YAxis tick={chartAxis} domain={[0, 1]} tickFormatter={value => percent.format(Number(value))} width={54}/>
            <Tooltip {...tooltipStyle} formatter={value => percent.format(Number(value))}/><Line type="linear" dataKey="completionRate" name={completionLabel} stroke={primary} strokeWidth={2} dot={{fill: primary,r:3}} isAnimationActive={false}/>
          </LineChart></ResponsiveContainer>
        </ChartCard>
        <ChartCard {...common} title={t('suite.chartBar')} summary={t('suite.chartBarSummary')} series={one(countLabel)}>
          <ResponsiveContainer width="100%" height="100%"><BarChart data={chartData} margin={chartMargin} accessibilityLayer title={t('suite.chartBar')}>
            {grid}<XAxis dataKey="month" tick={chartAxis} tickLine={false}/><YAxis tick={chartAxis} allowDecimals={false} width={40}/>
            <Tooltip {...tooltipStyle} formatter={value => number.format(Number(value))}/><Bar dataKey="total" name={countLabel} fill={primary} radius={[4,4,0,0]} isAnimationActive={false}/>
          </BarChart></ResponsiveContainer>
        </ChartCard>
        <ChartCard {...common} title={t('suite.chartStacked')} summary={t('suite.chartStackedSummary')} series={mix}>
          <ResponsiveContainer width="100%" height="100%"><BarChart data={chartData} margin={chartMargin} accessibilityLayer title={t('suite.chartStacked')}>
            {grid}<XAxis dataKey="month" tick={chartAxis} tickLine={false}/><YAxis tick={chartAxis} allowDecimals={false} width={40}/>
            <Tooltip {...tooltipStyle} formatter={value => number.format(Number(value))}/><Bar dataKey="digital" name={mix[0].label} stackId="channels" fill={primary} isAnimationActive={false}/><Bar dataKey="assisted" name={mix[1].label} stackId="channels" fill={secondary} radius={[4,4,0,0]} isAnimationActive={false}/>
          </BarChart></ResponsiveContainer>
        </ChartCard>
        <ChartCard {...common} title={t('suite.chartDonut')} summary={t('suite.chartDonutSummary')} series={mix}>
          <ResponsiveContainer width="100%" height="100%"><PieChart accessibilityLayer title={t('suite.chartDonut')}>
            <Pie data={composition} dataKey="value" nameKey="name" innerRadius="53%" outerRadius="82%" stroke="var(--color-card)" strokeWidth={2} isAnimationActive={false}>
              {composition.map(row => <Cell key={row.name} fill={row.fill}/>)}
            </Pie><Tooltip {...tooltipStyle} formatter={value => `${number.format(Number(value))} · ${percent.format(Number(value)/count)}`}/>
          </PieChart></ResponsiveContainer>
          <p className="sr-only">{composition.map(row => `${row.name}: ${number.format(row.value)} (${percent.format(row.value/count)})`).join('; ')}</p>
        </ChartCard>
        <section id={detailId} tabIndex={-1} aria-label={t('suite.chartDetail')} className="min-w-0 scroll-mt-20 rounded-lg border bg-card p-4">
          <h3 className="font-semibold">{t('suite.chartDetail')}</h3>
          <p className="mt-1 text-sm text-muted-foreground">{t('suite.chartDetailSummary')}</p>
          <dl className="my-3 grid grid-cols-2 gap-3 text-sm">
            {composition.map(row => <div key={row.name}><dt className="text-muted-foreground">{row.name}</dt><dd className="font-semibold tabular-nums">{number.format(row.value)} · {percent.format(row.value/count)}</dd></div>)}
          </dl>
          <Table aria-label={t('suite.chartDetail')} className="whitespace-nowrap tabular-nums">
            <TableHeader><TableRow><TableHead scope="col">{t('suite.chartMonth')}</TableHead><TableHead scope="col" className="text-right">{currentLabel}</TableHead>{compare&&<TableHead scope="col" className="text-right">{priorLabel}</TableHead>}<TableHead scope="col" className="text-right">{countLabel}</TableHead><TableHead scope="col" className="text-right">{mix[0].label}</TableHead><TableHead scope="col" className="text-right">{mix[1].label}</TableHead><TableHead scope="col" className="text-right">{completionLabel}</TableHead></TableRow></TableHeader>
            <TableBody>{chartData.map(row => <TableRow key={row.month}><TableCell>{row.month}</TableCell><TableCell className="text-right">{currency.format(row.current)}</TableCell>{compare&&<TableCell className="text-right">{currency.format(row.prior)}</TableCell>}<TableCell className="text-right">{number.format(row.total)}</TableCell><TableCell className="text-right">{number.format(row.digital)}</TableCell><TableCell className="text-right">{number.format(row.assisted)}</TableCell><TableCell className="text-right">{percent.format(row.completionRate)}</TableCell></TableRow>)}</TableBody>
          </Table>
        </section>
      </div>
    </>}
  </div>
}
