import { useUiLocale, t } from '@/lib/uiText'
import { formatDateValue, formatNumberValue } from '@/components/data-grid/utils/format'
import { useState } from 'react'
import { Edit2, Trash2, Thermometer, Cloud, Wind, Sun } from 'lucide-react'
import { toast } from 'sonner'
import { useTheme } from '@/lib/theme'
import { Button } from '@/components/ui/button'
import { DeleteDialog, PageHeader, StatsGrid, RemoteRecordLookup } from '@/components/common'
import {
  DataGrid,
  DataGridFilters,
  DataGridPagination,
  DataGridTable,
  DataGridToolbar,
  useDataGridContext,
} from '@/components/data-grid'
import type { GridRow } from '@/components/data-grid'
import { useGridAdapter } from '@/components/data-grid/hooks'
import { isWeatherConflict, isWeatherVersion, useDeleteForecast } from '@/services/weatherApi'
import type { WeatherForecast } from '@/services/weatherApi'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { weatherRendererRegistry } from '@/components/weather/weatherRendererRegistry'

interface WeatherListProps {
  onCreate: () => void
  onEdit: (forecast: WeatherForecast) => void
}

function toWeatherForecast(row: GridRow): WeatherForecast {
  const temperatureC = Number(row.TemperatureC)
  const safeTemperature = Number.isFinite(temperatureC) ? temperatureC : 0
  const rawDate = typeof row.Date === 'string' ? row.Date : ''
  return {
    id: Number(row.Id),
    date: rawDate.slice(0, 10),
    temperatureC: safeTemperature,
    temperatureF: Math.round((safeTemperature * 9) / 5 + 32),
    summary: typeof row.Summary === 'string' ? row.Summary : '',
    version: isWeatherVersion(row.__version) ? row.__version : '',
  }
}

interface WeatherGridContentProps {
  onCreate: () => void
  onEdit: (forecast: WeatherForecast) => void
  onDelete: (forecast: WeatherForecast) => void
  isDark: boolean
}

function WeatherGridContent({ onCreate, onEdit, onDelete, isDark }: WeatherGridContentProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const lookupAdapter = useGridAdapter({ adapter: grid.adapter })
  const [lookupOpen, setLookupOpen] = useState(false)
  const items = grid.data?.items ?? []
  const temperatures = items
    .map((row) => Number(row.TemperatureC))
    .filter((temperature) => Number.isFinite(temperature))

  const stats = items.length > 0 && grid.query.groupBy.length === 0 && temperatures.length > 0
    ? [
        { title: t('weather.total'), value: formatNumberValue(grid.data?.totalCount ?? items.length), icon: Cloud },
        {
          title: t('weather.average'),
          value: `${formatNumberValue(Math.round(temperatures.reduce((acc, value) => acc + value, 0) / Math.max(temperatures.length, 1)))}°C`,
          icon: Thermometer,
        },
        {
          title: t('weather.warmest'),
          value: `${formatNumberValue(temperatures.length > 0 ? Math.max(...temperatures) : 0)}°C`,
          icon: Sun,
        },
        {
          title: t('weather.coolest'),
          value: `${formatNumberValue(temperatures.length > 0 ? Math.min(...temperatures) : 0)}°C`,
          icon: Wind,
        },
      ]
    : []

  return (
    <div className="space-y-6">
      <PageHeader
        title={t('weather.title')}
        description={t('weather.description')}
        actionLabel={t('common.create')}
        onAction={onCreate}
        isDark={isDark}
      />

      {!grid.isLoading && !grid.error && stats.length > 0 && (
        <StatsGrid stats={stats} isDark={isDark} />
      )}

      <div className="space-y-3">
        <DataGridToolbar bulkActions={(selection) => {
          const selected = selection.scope === 'rows' && selection.count === 1
            ? items.find((row, index) => grid.getRowId(row, index) === selection.rowIds[0])
            : undefined
          return selected ? (
            <Button type="button" variant="outline" size="sm" onClick={() => onEdit(toWeatherForecast(selected))}>{t('weather.openSelected')}
            </Button>
          ) : null
        }}>
          <Button type="button" variant="outline" size="sm" onClick={() => setLookupOpen(true)}>{t('weather.lookup')}</Button>
        </DataGridToolbar>
        <DataGridFilters />
        <DataGridTable
          onRowActivate={(row) => onEdit(toWeatherForecast(row))}
          actionsLabel={t('grid.actions')}
          rowActions={(row) => {
            const forecast = toWeatherForecast(row)
            return (
              <div className="flex items-center justify-end gap-1">
                <Button
                  type="button"
                  variant="ghost"
                  size="icon"
                  aria-label={t('common.edit')}
                  title={t('common.edit')}
                  className="h-8 w-8 text-info hover:bg-info-muted hover:text-info"
                  onClick={() => onEdit(forecast)}
                >
                  <Edit2 className="h-3.5 w-3.5" aria-hidden="true" />
                </Button>
                <Button
                  type="button"
                  variant="ghost"
                  size="icon"
                  name="delete"
                  aria-label={t('common.delete')}
                  title={t('common.delete')}
                  className="h-8 w-8 text-muted-foreground hover:bg-destructive-muted hover:text-destructive"
                  disabled={!isWeatherVersion(forecast.version)}
                  onClick={() => onDelete(forecast)}
                >
                  <Trash2 className="h-3.5 w-3.5" aria-hidden="true" />
                </Button>
              </div>
            )
          }}
          emptyTitle={t('weather.emptyTitle')}
          emptyDescription={t('weather.emptyDescription')}
          emptyAction={(
            <Button type="button" variant="outline" size="sm" onClick={onCreate}>{t('weather.createFirst')}
            </Button>
          )}
        />
        <DataGridPagination />
        <Dialog open={lookupOpen} onOpenChange={setLookupOpen}>
          <DialogContent>
            <DialogHeader>
              <DialogTitle>{t('weather.lookup')}</DialogTitle>
              <DialogDescription>{t('weather.lookupDescription')}</DialogDescription>
            </DialogHeader>
            {lookupOpen && <RemoteRecordLookup
              sourceKey="WeatherForecasts"
              scopeKey="global-weather"
              loadPage={async ({ search, page, signal }) => {
                const result = await lookupAdapter.getData('WeatherForecasts', {
                  search: search || null, page, pageSize: 10, sorting: [{ id: 'Id', desc: false }], filters: [],
                }, { signal })
                return { items: result.items.map(toWeatherForecast), hasNextPage: result.hasNextPage }
              }}
              getId={forecast => Number.isSafeInteger(forecast.id) && forecast.id > 0 ? String(forecast.id) : ''}
              getLabel={forecast => t('weather.lookupLabel', {
                id: String(forecast.id),
                date: formatDateValue(forecast.date),
                summary: forecast.summary || t('weather.noSummary'),
              })}
              onSelect={forecast => {
                setLookupOpen(false)
                onEdit(forecast)
              }}
            />}
          </DialogContent>
        </Dialog>
      </div>
    </div>
  )
}

export function WeatherList({ onCreate, onEdit }: WeatherListProps) {
  useUiLocale()
  const [deleteForecast, setDeleteForecast] = useState<WeatherForecast | null>(null)
  const deleteMutation = useDeleteForecast()
  const { resolvedTheme } = useTheme()
  const isDark = resolvedTheme === 'dark'

  const confirmDelete = () => {
    if (deleteForecast && isWeatherVersion(deleteForecast.version)) {
      deleteMutation.mutate(deleteForecast, {
        onSuccess: () => {
          toast.success(t('weather.deleted'))
          setDeleteForecast(null)
        },
        onError: (error) => {
          toast.error(t(isWeatherConflict(error) ? 'weather.deleteConflict' : 'weather.deleteFailed'))
          setDeleteForecast(null)
        },
      })
    }
  }

  return (
    <>
      <DataGrid tableKey="WeatherForecasts" renderers={weatherRendererRegistry}>
        <WeatherGridContent
          onCreate={onCreate}
          onEdit={onEdit}
          onDelete={setDeleteForecast}
          isDark={isDark}
        />
      </DataGrid>

      <DeleteDialog
        isOpen={deleteForecast !== null}
        isDark={isDark}
        isPending={deleteMutation.isPending}
        title={t('weather.deleteTitle')}
        description={t('common.irreversible')}
        confirmLabel={t('common.delete')}
        onOpenChange={(open) => !open && setDeleteForecast(null)}
        onConfirm={confirmDelete}
      />
    </>
  )
}
