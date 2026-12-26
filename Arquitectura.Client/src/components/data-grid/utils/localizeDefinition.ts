import type { UiLocale } from '@/lib/uiText'
import type { GridDefinition } from '../types/grid'
import { isRecord } from './values'

// Only exact, repository-owned metadata identities and their known original labels
// are translated. Unknown/custom titles, options, view names and row values are untouched.
const weatherColumns: Readonly<Record<string, readonly [string, string]>> = {
  Id: ['ID', 'ID'],
  Date: ['Fecha', 'Date'],
  TemperatureC: ['Temperatura (°C)', 'Temperature (°C)'],
  Summary: ['Resumen', 'Summary'],
  CreatedAt: ['Creado', 'Created'],
  UpdatedAt: ['Actualizado', 'Updated'],
  CreatedBy: ['Creado por', 'Created by'],
  UpdatedBy: ['Actualizado por', 'Updated by'],
}
const weatherOptions: Readonly<Record<string, readonly [string, string]>> = {
  Freezing: ['Helado', 'Freezing'],
  Bracing: ['Muy frío', 'Bracing'],
  Chilly: ['Frío', 'Chilly'],
  Cool: ['Fresco', 'Cool'],
  Mild: ['Suave', 'Mild'],
  Warm: ['Templado', 'Warm'],
  Balmy: ['Cálido', 'Balmy'],
  Hot: ['Caluroso', 'Hot'],
  Sweltering: ['Sofocante', 'Sweltering'],
  Scorching: ['Calor extremo', 'Scorching'],
}

function known(value: string, key: string, catalog: Readonly<Record<string, readonly [string, string]>>) {
  const match = Object.prototype.hasOwnProperty.call(catalog, key) ? catalog[key] : undefined
  return match && match[0] === value ? match[1] : value
}

export function localizeGridDefinition(definition: GridDefinition | null, locale: UiLocale): GridDefinition | null {
  if (!definition || locale === 'es-ES' || definition.tableKey !== 'WeatherForecasts') return definition
  return {
    ...definition,
    title: definition.title === 'Pronósticos del tiempo' ? 'Weather forecasts' : definition.title,
    description: definition.description === 'Pronósticos registrados' ? 'Registered forecasts' : definition.description,
    columns: definition.columns.map(column => {
      const title = known(column.title, column.key, weatherColumns)
      const metadata = column.key === 'Summary' && isRecord(column.metadata) && Array.isArray(column.metadata.options)
        ? { ...column.metadata, options: column.metadata.options.map((option: unknown) => isRecord(option) && typeof option.label === 'string' && typeof option.value === 'string'
          ? { ...option, label: known(option.label, option.value, weatherOptions) } : option) }
        : column.metadata
      return { ...column, title, metadata }
    }),
  }
}
