import { t } from '@/lib/uiText'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { API_BASE } from '@/lib/constants'
import { assertCurrentSession, getValidAccessToken, useAuthStore } from '@/stores/authStore'

import { problemMessage } from '@/lib/problem'

async function ensureOk(res: Response, fallback: string): Promise<void> {
  if (res.ok) return
  const problem = await res.json().catch(() => null)
  throw Object.assign(new Error(problemMessage(problem, fallback)), { problem })
}

// Types
export interface WeatherForecast {
  id: number
  date: string
  temperatureC: number
  temperatureF: number
  summary: string
}

export interface CreateForecastRequest {
  date: string
  temperatureC: number
  summary: string
}

// API functions
export const weatherApi = {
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

  update: async (id: number, data: CreateForecastRequest, epoch = useAuthStore.getState().sessionEpoch): Promise<WeatherForecast> => {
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

  delete: async (id: number, epoch = useAuthStore.getState().sessionEpoch): Promise<void> => {
    const accessToken = await getValidAccessToken(epoch)
    assertCurrentSession(epoch)
    const res = await fetch(`${API_BASE}/api/weatherforecast/${id}`, {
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
    mutationFn: ({ id, data }: { id: number; data: CreateForecastRequest }) =>
      weatherApi.update(id, data, epoch),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['grids', 'WeatherForecasts', 'data'] })
    },
  })
}

export function useDeleteForecast() {
  const epoch = useAuthStore((state) => state.sessionEpoch)
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: number) => weatherApi.delete(id, epoch),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['grids', 'WeatherForecasts', 'data'] })
    },
  })
}
