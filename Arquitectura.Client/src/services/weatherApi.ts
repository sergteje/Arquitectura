import { t } from '@/lib/uiText'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { API_BASE } from '@/lib/constants'
import { assertCurrentSession, getValidAccessToken, useAuthStore } from '@/stores/authStore'

import { problemMessage } from '@/lib/problem'

async function ensureOk(res: Response, fallback: string): Promise<void> {
  if (res.ok) return
  const problem = await res.json().catch(() => null)
  throw Object.assign(new Error(problemMessage(problem, fallback)), { problem, status: res.status })
}

// Types
export interface WeatherForecast {
  id: number
  date: string
  temperatureC: number
  temperatureF: number
  summary: string
  version: string
}

export interface CreateForecastRequest {
  date: string
  temperatureC: number
  summary: string
}

export interface UpdateForecastRequest extends CreateForecastRequest {
  expectedVersion: string
}

export function isWeatherVersion(value: unknown): value is string {
  return typeof value === 'string' && value.length === 16 && /^[0-9a-f]{16}$/i.test(value)
}

function weatherErrorStatus(error: unknown): unknown {
  return typeof error === 'object' && error !== null && 'status' in error ? error.status : undefined
}

export function isWeatherConflict(error: unknown): boolean {
  return weatherErrorStatus(error) === 409
}

export function isWeatherMissing(error: unknown): boolean {
  return weatherErrorStatus(error) === 404
}

// API functions
export const weatherApi = {
  get: async (id: number, epoch = useAuthStore.getState().sessionEpoch): Promise<WeatherForecast> => {
    const accessToken = await getValidAccessToken(epoch)
    assertCurrentSession(epoch)
    const res = await fetch(`${API_BASE}/api/weatherforecast/${id}?fresh=true`, {
      cache: 'no-store',
      headers: accessToken ? { 'Authorization': `Bearer ${accessToken}` } : {},
    })
    await ensureOk(res, t('weather.reloadFailed'))
    const result = await res.json() as WeatherForecast
    assertCurrentSession(epoch)
    if (result.id !== id || !isWeatherVersion(result.version) || typeof result.date !== 'string'
      || !Number.isInteger(result.temperatureC) || typeof result.summary !== 'string') {
      throw new Error(t('weather.reloadFailed'))
    }
    return result
  },

  create: async (data: CreateForecastRequest, epoch = useAuthStore.getState().sessionEpoch): Promise<WeatherForecast> => {
    const accessToken = await getValidAccessToken(epoch)
    assertCurrentSession(epoch)
    const res = await fetch(`${API_BASE}/api/weatherforecast`, {
      method: 'POST',
      headers: { 
        'Content-Type': 'application/json',
        ...(accessToken ? { 'Authorization': `Bearer ${accessToken}` } : {})
      },
      body: JSON.stringify(data),
    })
    await ensureOk(res, t('weather.createFailed'))
    const result = await res.json() as WeatherForecast
    assertCurrentSession(epoch)
    return result
  },

  update: async (id: number, data: UpdateForecastRequest, epoch = useAuthStore.getState().sessionEpoch): Promise<WeatherForecast> => {
    const accessToken = await getValidAccessToken(epoch)
    assertCurrentSession(epoch)
    const res = await fetch(`${API_BASE}/api/weatherforecast/${id}`, {
      method: 'PUT',
      headers: { 
        'Content-Type': 'application/json',
        ...(accessToken ? { 'Authorization': `Bearer ${accessToken}` } : {})
      },
      body: JSON.stringify(data),
    })
    await ensureOk(res, t('weather.updateFailed'))
    const result = await res.json() as WeatherForecast
    assertCurrentSession(epoch)
    return result
  },

  delete: async (id: number, expectedVersion: string, epoch = useAuthStore.getState().sessionEpoch): Promise<void> => {
    const accessToken = await getValidAccessToken(epoch)
    assertCurrentSession(epoch)
    const res = await fetch(`${API_BASE}/api/weatherforecast/${id}?expectedVersion=${encodeURIComponent(expectedVersion)}`, {
      method: 'DELETE',
      headers: accessToken ? { 'Authorization': `Bearer ${accessToken}` } : {},
    })
    await ensureOk(res, t('api.deleteForecast'))
    assertCurrentSession(epoch)
  },
}

// Hooks
export function useCreateForecast() {
  const epoch = useAuthStore((state) => state.sessionEpoch)
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (data: CreateForecastRequest) => weatherApi.create(data, epoch),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['grids', 'WeatherForecasts', 'data'] })
    },
  })
}

export function useUpdateForecast() {
  const epoch = useAuthStore((state) => state.sessionEpoch)
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, data }: { id: number; data: UpdateForecastRequest }) =>
      weatherApi.update(id, data, epoch),
    onError: (error) => {
      if (isWeatherConflict(error) || isWeatherMissing(error)) {
        queryClient.invalidateQueries({ queryKey: ['grids', 'WeatherForecasts', 'data'] })
      }
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['grids', 'WeatherForecasts', 'data'] })
    },
  })
}

export function useDeleteForecast() {
  const epoch = useAuthStore((state) => state.sessionEpoch)
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, version }: Pick<WeatherForecast, 'id' | 'version'>) => weatherApi.delete(id, version, epoch),
    onError: (error) => {
      if (isWeatherConflict(error) || isWeatherMissing(error)) {
        queryClient.invalidateQueries({ queryKey: ['grids', 'WeatherForecasts', 'data'] })
      }
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['grids', 'WeatherForecasts', 'data'] })
    },
  })
}
