import { useState } from 'react'
import { CommandPalette, type CommandEntry } from '@/components/ui/command-palette'
import { Kbd } from '@/components/ui/kbd'
import { HelpTooltip } from '@/components/ui/tooltip'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'

const commands = [
  { id: 'preview', labelKey: 'suite.productivity.preview', groupKey: 'suite.productivity.actions' },
  { id: 'history', labelKey: 'suite.productivity.history', groupKey: 'suite.productivity.actions' },
  { id: 'help', labelKey: 'suite.productivity.help', groupKey: 'suite.productivity.information' },
] as const satisfies readonly CommandEntry[]

export function ProductivityExamples() {
  useUiLocale()
  const [selected, setSelected] = useState<UiTextKey | null>(null)
  return <div className="space-y-3">
    <CommandPalette entries={commands} demo onChoose={id => {
      const command = commands.find(entry => entry.id === id)
      if (command) setSelected(command.labelKey)
    }}/>
    <p role="status" className="rounded-md border bg-muted/40 p-3 text-sm">
      {selected ? t('suite.productivity.selected', { name: t(selected) }) : t('suite.productivity.notSelected')}
    </p>
    <div className="flex flex-wrap items-center gap-2">
      <HelpTooltip label={t('suite.productivity.helpLabel')}>{t('suite.productivity.helpText')}</HelpTooltip>
      <span className="text-sm">{t('suite.productivity.helpVisible')}</span>
    </div>
    <p className="flex flex-wrap items-center gap-1 text-sm"><Kbd>Ctrl</Kbd>/<Kbd>⌘</Kbd><Kbd>K</Kbd> {t('suite.productivity.shortcut')}</p>
  </div>
}
