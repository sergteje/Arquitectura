import { useRef, type ReactNode } from 'react'
import { Combobox } from '@base-ui/react/combobox'
import { Check, ChevronDown, X } from 'lucide-react'
import { Field, type FieldProps } from './fields'
import { t, useUiLocale } from '@/lib/uiText'

/** Identity and wire value remain exact strings, never coerced to JS numbers. */
export interface RecordOption {
  id: string
  label: string
  code?: string
  disabled?: boolean
}
export interface RecordOptionGroup { label: string; items: readonly RecordOption[] }

interface Props extends FieldProps {
  name?: string
  groups?: readonly RecordOptionGroup[]
  items?: readonly RecordOption[]
  filteredItems?: readonly RecordOption[]
  value: readonly RecordOption[]
  onValueChange: (value: RecordOption[]) => void
  multiple?: boolean
  disabled?: boolean
  readOnly?: boolean
  required?: boolean
  search?: string
  onSearchChange?: (search: string) => void
  pending?: boolean
  failed?: boolean
  footer?: ReactNode
}

function Option({ item }: {item: RecordOption}) {
  return <Combobox.Item value={item} disabled={item.disabled}
    className="flex min-h-11 cursor-default select-none items-center gap-2 rounded-md px-2.5 py-2 text-sm data-highlighted:bg-accent data-highlighted:text-accent-foreground data-disabled:opacity-50 sm:min-h-9">
    <div className="min-w-0 flex-1"><span className="block break-words">{item.label}</span>
      {item.code && <span className="block break-all font-mono text-xs text-muted-foreground">{item.code}</span>}</div>
    <Combobox.ItemIndicator className="ml-auto shrink-0 text-primary"><Check className="size-4" aria-hidden/></Combobox.ItemIndicator>
  </Combobox.Item>
}

/** Local or externally filtered field. Base UI owns selection/focus/keyboard/form semantics;
 * features own IDs, remote authorization, validation and the selected records. */
export function RecordComboboxField({
  groups, items = [], filteredItems, value, onValueChange, multiple = false, disabled, readOnly,
  required, name, search, onSearchChange, pending, failed, footer, ...field
}: Props) {
  const locale = useUiLocale()
  const anchor = useRef<HTMLDivElement>(null)
  const { contains } = Combobox.useFilter({ locale, multiple, value: multiple ? value : value[0] })
  const common = {
    name, required, disabled, readOnly, locale,
    items: groups ?? items, filteredItems,
    itemToStringLabel: (item: RecordOption) => item.label,
    itemToStringValue: (item: RecordOption) => item.id,
    isItemEqualToValue: (item: RecordOption, selected: RecordOption) => item.id === selected.id,
    filter: filteredItems !== undefined ? null : (item: RecordOption, query: string) =>
      contains(item, query, record => [record.label, record.code, record.id].filter(Boolean).join(' ')),
    inputValue: search,
    onInputValueChange: onSearchChange ? (next: string, details: Combobox.Root.ChangeEventDetails) => {
      // Base UI normally clears a multiple filter when the popup closes. For a
      // server window, dismissing the list must not erase the failed query/page
      // before the user can retry it. Item selection and explicit clear still reset.
      if (details.reason === 'input-clear' && !details.isItemPress) {
        details.cancel()
        return
      }
      onSearchChange(next)
    } : undefined,
    autoHighlight: true,
  }
  return <Field {...field}>{control => {
    const input = <Combobox.Input {...control} aria-description={multiple ? t('combobox.inputHelp') : undefined}
      aria-required={required} placeholder={t('combobox.placeholder')}
      className="min-h-10 min-w-16 flex-1 bg-transparent px-2 py-1 text-sm text-foreground outline-none placeholder:text-muted-foreground disabled:cursor-not-allowed sm:min-h-8"/>
    const buttons = !readOnly && <>
      {value.length > 0 && <Combobox.Clear aria-label={t('combobox.clear')} className="flex size-11 shrink-0 items-center justify-center rounded text-muted-foreground hover:bg-accent focus-visible:ring-2 focus-visible:ring-ring sm:size-8"><X className="size-4" aria-hidden/></Combobox.Clear>}
      <Combobox.Trigger aria-label={t('combobox.open')} className="flex size-11 shrink-0 items-center justify-center rounded text-muted-foreground hover:bg-accent focus-visible:ring-2 focus-visible:ring-ring sm:size-8"><ChevronDown className="size-4" aria-hidden/></Combobox.Trigger>
    </>
    const frameClass = 'flex min-h-11 min-w-0 items-center rounded-md border p-0.5 focus-within:ring-2 focus-within:ring-ring focus-within:ring-offset-2 focus-within:ring-offset-background sm:min-h-9 '+
      (control['aria-invalid']?'border-destructive ':'border-input ')+(readOnly?'bg-muted ':'bg-card ')+(disabled?'opacity-50':'')
    const content = <>
      {multiple ? <Combobox.Chips ref={anchor} aria-label={t('combobox.selected')} className={frameClass+' flex-wrap gap-1'}>
        {value.map(item => <Combobox.Chip key={item.id} aria-description={t('combobox.chipHelp')}
          className="inline-flex max-w-full items-center gap-1 rounded bg-accent px-2 text-xs font-medium text-accent-foreground focus-visible:ring-2 focus-visible:ring-ring">
          <span className="min-w-0 break-words">{item.label}</span>
          {!readOnly && <Combobox.ChipRemove aria-label={t('combobox.remove',{label:item.label})} className="flex size-11 shrink-0 items-center justify-center rounded hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring sm:size-7"><X className="size-3.5" aria-hidden/></Combobox.ChipRemove>}
        </Combobox.Chip>)}
        {input}{buttons}
      </Combobox.Chips> : <Combobox.InputGroup ref={anchor} className={frameClass}>{input}{buttons}</Combobox.InputGroup>}
      <Combobox.Portal>
        <Combobox.Positioner anchor={anchor} sideOffset={4} align="start" className="z-[70] w-[var(--anchor-width)] max-w-[var(--available-width)]">
          <Combobox.Popup className="max-h-[var(--available-height)] overflow-y-auto rounded-md border bg-popover p-1.5 text-popover-foreground shadow-md">
            <Combobox.Status className="px-2 text-sm text-muted-foreground">{pending ? t('lookup.loading') : failed ? t('lookup.failed') : null}</Combobox.Status>
            {!pending && !failed && <Combobox.Empty className="px-2 py-2 text-sm text-muted-foreground">{t('lookup.empty')}</Combobox.Empty>}
            <Combobox.List className="space-y-1">
              {groups ? (group: RecordOptionGroup) => <Combobox.Group key={group.label} items={group.items}>
                <Combobox.GroupLabel className="px-2 py-1 text-xs font-semibold text-muted-foreground">{group.label}</Combobox.GroupLabel>
                <Combobox.Collection>{(item: RecordOption) => <Option key={item.id} item={item}/>}</Combobox.Collection>
              </Combobox.Group> : (item: RecordOption) => <Option key={item.id} item={item}/>}
            </Combobox.List>
          </Combobox.Popup>
        </Combobox.Positioner>
      </Combobox.Portal>
      {footer}
    </>
    return multiple
      ? <Combobox.Root<RecordOption, true> {...common} id={control.id} multiple value={value}
          onValueChange={next => {if (!disabled && !readOnly) onValueChange(next)}}>{content}</Combobox.Root>
      : <Combobox.Root<RecordOption> {...common} id={control.id} value={value[0] ?? null}
          onValueChange={next => {if (!disabled && !readOnly) onValueChange(next ? [next] : [])}}>{content}</Combobox.Root>
  }}</Field>
}
