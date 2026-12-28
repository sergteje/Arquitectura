import { useState } from 'react'
import { SelectField } from '@/components/ui/fields'
import { HierarchicalSelector, type HierarchyNode } from '@/shared/ui/hierarchicalSelector'
import { t, useUiLocale } from '@/lib/uiText'

export function HierarchyExamples() {
  useUiLocale()
  const [accounts, setAccounts] = useState<string[]>([])
  const [locations, setLocations] = useState<string[]>([])
  const [mode, setMode] = useState<'normal' | 'loading' | 'empty' | 'error'>('normal')
  const [readOnly, setReadOnly] = useState(false)
  const [disabled, setDisabled] = useState(false)
  const accountNodes: HierarchyNode[] = [
    { id: 'assets', label: t('suite.tree.assets'), children: [
      { id: 'cashGroup', label: t('suite.tree.cashGroup'), children: [
        { id: '9007199254740993', label: t('suite.tree.cash') },
        { id: '9007199254740995', label: t('suite.tree.bank') },
      ] },
      { id: 'inventory', label: t('suite.tree.inventory'), disabled: true },
    ] },
    { id: 'liabilities', label: t('suite.tree.liabilities'), children: [
      { id: '9007199254740997', label: t('suite.tree.suppliers') },
    ] },
  ]
  const locationNodes: HierarchyNode[] = [
    { id: 'warehouse-x', label: t('suite.tree.warehouse'), children: [
      { id: 'zone-a', label: t('suite.tree.zoneA'), selectable: true, children: [
        { id: 'bin-a1', label: t('suite.tree.binA1') }, { id: 'bin-a2', label: t('suite.tree.binA2') },
      ] },
      { id: 'zone-b', label: t('suite.tree.zoneB'), disabled: true, children: [{ id: 'bin-b1', label: t('suite.tree.binB1') }] },
    ] },
  ]
  return <div className="min-w-0 space-y-4">
    <SelectField label={t('suite.dataState')} value={mode} onChange={event => {
      const value = event.target.value
      if (value === 'normal' || value === 'loading' || value === 'empty' || value === 'error') setMode(value)
    }}>
      <option value="normal">{t('suite.normal')}</option><option value="loading">{t('suite.loading')}</option>
      <option value="empty">{t('suite.empty')}</option><option value="error">{t('suite.error')}</option>
    </SelectField>
    <div className="flex flex-wrap gap-3 text-sm">
      <label className="flex items-center gap-2"><input type="checkbox" checked={readOnly} onChange={event => setReadOnly(event.target.checked)}/>{t('suite.locked')}</label>
      <label className="flex items-center gap-2"><input type="checkbox" checked={disabled} onChange={event => setDisabled(event.target.checked)}/>{t('suite.disabled')}</label>
    </div>
    <div className="min-w-0 rounded-lg border p-3">
      <p className="mb-3 text-xs text-muted-foreground">{t('suite.tree.accountHint')}</p>
      <HierarchicalSelector label={t('suite.tree.accounts')} nodes={mode === 'empty' ? [] : accountNodes}
        status={mode === 'loading' || mode === 'error' ? mode : 'ready'} selectedIds={accounts}
        onSelectionChange={setAccounts} readOnly={readOnly} disabled={disabled}/>
    </div>
    <div className="min-w-0 rounded-lg border p-3">
      <p className="mb-3 text-xs text-muted-foreground">{t('suite.tree.locationHint')}</p>
      <HierarchicalSelector label={t('suite.tree.locations')} nodes={locationNodes} selectedIds={locations}
        onSelectionChange={setLocations} multiple readOnly={readOnly} disabled={disabled}/>
    </div>
  </div>
}
