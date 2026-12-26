import { useId } from 'react'
import { setUiLocale, t, useUiLocale, type UiLocale } from '@/lib/uiText'

export function LanguageSelect() {
  const locale = useUiLocale()
  const id = useId()
  return <div className="flex items-center gap-2">
    <label htmlFor={id} className="sr-only">{t('app.language')}</label>
    <select id={id} value={locale} onChange={event => setUiLocale(event.target.value as UiLocale)}
      className="rounded-md border bg-background px-2 py-1.5 text-sm text-foreground">
      <option value="es-ES" lang="es-ES">Español</option>
      <option value="en-US" lang="en-US">English</option>
    </select>
  </div>
}
