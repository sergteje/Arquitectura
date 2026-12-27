import { useState } from 'react'
import { Blocks, Package } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardFooter, CardHeader, CardTitle } from '@/components/ui/card'
import { SelectField } from '@/components/ui/fields'
import { Skeleton } from '@/components/ui/skeleton'
import { Table, TableBody, TableCaption, TableCell, TableHead, TableHeader, TableRow, TableFooter } from '@/components/ui/table'
import { StatsGrid } from '@/components/common/StatsGrid'
import { useTheme } from '@/lib/theme'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'

const states = ['normal', 'loading', 'empty', 'error', 'success'] as const
type State = typeof states[number]
const stateKeys: Record<State, UiTextKey> = {
  normal: 'suite.normal', loading: 'suite.loading', empty: 'suite.empty', error: 'suite.error', success: 'suite.success',
}
const rows = [{ code: 'DEMO-01', label: 'suite.optionA', total: 25.5 }, { code: 'DEMO-02', label: 'suite.optionB', total: 42 }] as const

export function DataExamples() {
  const locale = useUiLocale()
  const { resolvedTheme } = useTheme()
  const [state, setState] = useState<State>('normal')
  const number = new Intl.NumberFormat(locale, { minimumFractionDigits: 2, maximumFractionDigits: 2 })
  return <>
    <SelectField label={t('suite.dataState')} value={state} onChange={event => {
      const value = states.find(item => item === event.target.value)
      if (value) setState(value)
    }}>
      {states.map(item => <option key={item} value={item}>{t(stateKeys[item])}</option>)}
    </SelectField>
    <Card className="min-w-0 shadow-none">
      <CardHeader className="p-3">
        <CardTitle>{t('suite.exampleRecords')}</CardTitle><CardDescription>{t(stateKeys[state])}</CardDescription>
      </CardHeader>
      <CardContent className="min-w-0 p-3 pt-0">
        {state === 'loading' ? <div role="status" aria-busy="true" className="space-y-2">
          <p className="text-sm text-muted-foreground">{t('suite.loading')}</p>
          <Skeleton aria-hidden="true" className="h-8 w-full"/><Skeleton aria-hidden="true" className="h-8 w-3/4"/>
        </div> : state === 'empty' ? <p role="status" className="py-4 text-sm text-muted-foreground">{t('suite.emptyMessage')}</p>
        : state === 'error' ? <p role="alert" className="py-4 text-sm text-destructive">{t('suite.errorMessage')}</p>
        : <>
          {state === 'success' && <p role="status" className="mb-2 text-sm text-success">{t('suite.successMessage')}</p>}
          <Table aria-label={t('suite.demoTable')}>
            <TableCaption>{t('suite.demoTable')}</TableCaption>
            <TableHeader><TableRow><TableHead>{t('suite.reference')}</TableHead><TableHead>{t('suite.item')}</TableHead><TableHead className="text-right">{t('suite.total')}</TableHead></TableRow></TableHeader>
            <TableBody>{rows.map(row => <TableRow key={row.code}><TableCell>{row.code}</TableCell><TableCell>{t(row.label)}</TableCell><TableCell className="text-right tabular-nums">{number.format(row.total)}</TableCell></TableRow>)}</TableBody>
            <TableFooter><TableRow><TableCell colSpan={2}>{t('suite.total')}</TableCell><TableCell className="text-right tabular-nums">{number.format(67.5)}</TableCell></TableRow></TableFooter>
          </Table>
        </>}
      </CardContent>
      <CardFooter className="p-3 pt-0">
        <Button type="button" variant="outline" onClick={() => setState('normal')}>{t('suite.reset')}</Button>
      </CardFooter>
    </Card>
    <div aria-label={t('suite.stats')} role="region">
      <StatsGrid isDark={resolvedTheme === 'dark'} stats={[
        { title: t('suite.count'), value: rows.length, icon: Package },
        { title: t('suite.total'), value: number.format(67.5), icon: Blocks },
      ]}/>
    </div>
  </>
}
