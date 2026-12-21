import { createRendererRegistry } from '@/components/data-grid'
import {
  WeatherDateRenderer,
  WeatherIdRenderer,
  WeatherSummaryRenderer,
  WeatherTemperatureRenderer,
} from './weatherRenderers'

export const weatherRendererRegistry = createRendererRegistry()
  .registerColumn('Id', WeatherIdRenderer)
  .registerColumn('Date', WeatherDateRenderer)
  .registerColumn('TemperatureC', WeatherTemperatureRenderer)
  .registerColumn('Summary', WeatherSummaryRenderer)
