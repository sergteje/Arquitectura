import type { GridQueryRequest } from '../../types/grid'

export const gridQueryKeys = {
  all: (tableKey: string) => ['grids', tableKey] as const,
  definition: (tableKey: string) => ['grids', tableKey, 'definition'] as const,
  data: (tableKey: string, request: GridQueryRequest) =>
    ['grids', tableKey, 'data', request] as const,
  groupDetails: (tableKey: string, request: GridQueryRequest) =>
    ['grids', tableKey, 'data', 'groupDetails', request] as const,
  preferences: (tableKey: string) => ['grids', tableKey, 'preferences'] as const,
  views: (tableKey: string) => ['grids', tableKey, 'views'] as const,
  view: (tableKey: string, id: number) => ['grids', tableKey, 'views', id] as const,
  exportStatus: (tableKey: string, requestId: string) =>
    ['grids', tableKey, 'exports', requestId] as const,
}
