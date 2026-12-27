import { useState } from 'react'
import { SelectField } from '@/components/ui/fields'
import { InlineFeedback, StatusBadge, OperationalPanel, type StatusTone } from '@/shared/ui/operationalFeedback'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'

const tones: { tone: StatusTone; label: UiTextKey }[] = [
  { tone: 'neutral', label: 'suite.neutral' },
  { tone: 'info', label: 'suite.info' },
  { tone: 'success', label: 'suite.success' },
  { tone: 'warning', label: 'suite.warning' },
  { tone: 'destructive', label: 'suite.error' },
]

export function FeedbackExamples() {
  useUiLocale()
  const [density, setDensity] = useState<'compact' | 'comfortable'>('comfortable')
  return <>
    <SelectField label={t('suite.density')} value={density} onChange={event => {
      setDensity(event.target.value === 'compact' ? 'compact' : 'comfortable')
    }}>
      <option value="compact">{t('suite.compact')}</option>
      <option value="comfortable">{t('suite.comfortable')}</option>
    </SelectField>
    <OperationalPanel aria-label={t('suite.examplePanel')} density={density}>
      {tones.map(({ tone, label }) => <div key={tone} className="space-y-2">
        <StatusBadge tone={tone}>{t(label)}</StatusBadge>
        <InlineFeedback tone={tone} role={tone === 'warning' || tone === 'destructive' ? 'alert' : 'status'}>{t(label)}</InlineFeedback>
      </div>)}
    </OperationalPanel>
  </>
}
