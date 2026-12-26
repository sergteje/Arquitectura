import { useUiLocale, t } from '@/lib/uiText'
import type { GridRendererProps } from '@/components/data-grid'
import { formatDateValue, formatTextValue, formatNumberValue, resolveEnumLabel } from '@/components/data-grid/utils'

function temperatureIcon(temperature: number): string {
  if (temperature >= 30) return '🔥'
  if (temperature >= 20) return '☀️'
  if (temperature >= 10) return '⛅'
  if (temperature >= 0) return '❄️'
  if (temperature >= -10) return '🥶'
  return '🧊'
}

export function WeatherIdRenderer({ value }: GridRendererProps) {
  return <span className="text-muted-foreground">#{formatTextValue(value)}</span>
}

export function WeatherDateRenderer({ value }: GridRendererProps) {
  useUiLocale()
  return (
    <span className="rounded-md bg-blue-500/15 px-2 py-1 text-blue-700 dark:text-blue-300">
      {formatDateValue(value)}
    </span>
  )
}

export function WeatherTemperatureRenderer({ value }: GridRendererProps) {
  useUiLocale()
  const temperature = Number(value)
  const celsius = Number.isFinite(temperature) ? temperature : 0
  const fahrenheit = Math.round((celsius * 9) / 5 + 32)
  const colorClass =
    celsius > 20
      ? 'text-red-600 dark:text-red-400'
      : celsius < 5
        ? 'text-blue-600 dark:text-blue-400'
        : 'text-amber-600 dark:text-amber-400'

  return (
    <span className="inline-flex items-baseline gap-1 whitespace-nowrap">
      <span aria-hidden="true">{temperatureIcon(celsius)}</span>
      <span className={`text-base font-bold ${colorClass}`}>{formatNumberValue(celsius)}°C</span>
      <span className="text-xs text-muted-foreground">/{formatNumberValue(fahrenheit)}°F</span>
    </span>
  )
}

export function WeatherSummaryRenderer({ value, column }: GridRendererProps) {
  useUiLocale()
  const summary = formatTextValue(value)
  if (summary === '') {
    return <span className="italic text-muted-foreground">{t('weather.noSummary')}</span>
  }

  return <span>{resolveEnumLabel(column, value)}</span>
}
