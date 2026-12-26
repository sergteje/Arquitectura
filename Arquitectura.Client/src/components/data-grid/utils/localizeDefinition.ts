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

const labRequestColumns: Readonly<Record<string, readonly [string, string]>> = {
  Id: ['ID', 'ID'], Subject: ['Asunto', 'Subject'], Notes: ['Notas', 'Notes'], State: ['Estado', 'State'],
  LineCount: ['Líneas', 'Lines'], CreatedAt: ['Creado', 'Created'], UpdatedAt: ['Actualizado', 'Updated'],
}
const labStateOptions: Readonly<Record<string, readonly [string, string]>> = {
  draft: ['Borrador', 'Draft'], submitted: ['Enviada', 'Submitted'],
  approved: ['Aprobada', 'Approved'], rejected: ['Rechazada', 'Rejected'], executed: ['Ejecutada', 'Executed'],
}

function known(value: string, key: string, catalog: Readonly<Record<string, readonly [string, string]>>) {
  const match = Object.prototype.hasOwnProperty.call(catalog, key) ? catalog[key] : undefined
  return match && match[0] === value ? match[1] : value
}

export function localizeGridDefinition(definition: GridDefinition | null, locale: UiLocale): GridDefinition | null {
  if (!definition || locale === 'es-ES') return definition
  const weather = definition.tableKey === 'WeatherForecasts'
  const labRequests = definition.tableKey === 'LabRequests'
  if (!weather && !labRequests) return definition
  const columns = weather ? weatherColumns : labRequestColumns
  return {
    ...definition,
    title: weather && definition.title === 'Pronósticos del tiempo' ? 'Weather forecasts'
      : labRequests && definition.title === 'Solicitudes de laboratorio' ? 'Laboratory requests' : definition.title,
    description: weather && definition.description === 'Pronósticos registrados' ? 'Registered forecasts'
      : labRequests && definition.description === 'Solicitudes ficticias de la organización' ? 'Fictitious organization requests' : definition.description,
    columns: definition.columns.map(column => {
      const title = known(column.title, column.key, columns)
      const options = weather && column.key === 'Summary' ? weatherOptions
        : labRequests && column.key === 'State' ? labStateOptions : null
      const metadata = options && isRecord(column.metadata) && Array.isArray(column.metadata.options)
        ? { ...column.metadata, options: column.metadata.options.map((option: unknown) => isRecord(option) && typeof option.label === 'string' && typeof option.value === 'string'
          ? { ...option, label: known(option.label, option.value, options) } : option) }
        : column.metadata
      return { ...column, title, metadata }
    }),
  }
}
