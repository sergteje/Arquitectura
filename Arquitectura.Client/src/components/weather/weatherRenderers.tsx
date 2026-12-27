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
    <span className="rounded-md bg-info-muted px-2 py-1 text-info">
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
      ? 'text-destructive'
      : celsius < 5
        ? 'text-info'
        : 'text-warning'

  return (
    <span className="inline-flex items-baseline gap-1 whitespace-nowrap">
      <span aria-hidden="true">{temperatureIcon(celsius)}</span>
      <span className={`text-sm font-semibold tabular-nums ${colorClass}`}>{formatNumberValue(celsius)}°C</span>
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
