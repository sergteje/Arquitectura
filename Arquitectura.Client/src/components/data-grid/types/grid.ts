export type GridRow = Record<string, unknown>

export type GridRowSelectionState = Record<string, true>

export type GridDensity = 'comfortable' | 'compact' | 'spacious'

export type GridAlignment = 'left' | 'center' | 'right'

export type GridPinnedSide = 'left' | 'right'

export interface GridCapabilities {
  globalSearch: boolean
  columnReorder: boolean
  columnResize: boolean
  columnVisibility: boolean
  columnPinning: boolean
  selection: boolean
  export: boolean
}

export interface GridColumnDefinition {
  key: string
  title: string
  description: string | null
  dataType: string
  renderer: string | null
  format: string | null
  defaultVisible: boolean
  order: number
  width: number | null
  minWidth: number | null
  maxWidth: number | null
  alignment: GridAlignment | null
  sortable: boolean
  filterable: boolean
  searchable: boolean
  resizable: boolean
  reorderable: boolean
  pinnable: boolean
  alwaysVisible: boolean
  filterType: string | null
  allowedOperators: string[]
  defaultValue: string | null
  metadata: unknown
}

export interface GridDefinition {
  tableKey: string
  title: string
  description: string | null
  definitionVersion: number
  defaultPageSize: number
  maxPageSize: number
  defaultDensity: GridDensity
  capabilities: GridCapabilities
  columns: GridColumnDefinition[]
}

export interface GridDefinitionSummary {
  tableKey: string
  title: string
  description: string | null
  definitionVersion: number
}

export interface GridSortEntry {
  id: string
  desc: boolean
}

export interface GridFilterEntry {
  id: string
  operator: string
  value?: unknown
}

export interface GridFilterGroup {
  operator: 'and' | 'or'
  filters: GridFilterEntry[]
  groups: GridFilterGroup[]
}

export interface GridQueryRequest {
  page: number
  pageSize: number
  search: string | null
  sorting: GridSortEntry[]
  filters: GridFilterEntry[]
  filterGroup?: GridFilterGroup
  groupBy?: string[] | null
  /** Exact grouped values for a read-only drill-down (distinct from ordinary filters). */
  groupPath?: { id: string; value: unknown }[]
}

export interface GridDataResponse<TData extends GridRow = GridRow> {
  items: TData[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
  hasNextPage: boolean
  hasPreviousPage: boolean
}

export interface GridColumnPreference {
  key: string
  visible: boolean
  order: number
  width?: number | null
  pinned?: GridPinnedSide | null
}

export interface GridPreferences {
  columns: GridColumnPreference[]
  sorting: GridSortEntry[]
  density: GridDensity
  pageSize: number
}

export interface GridPreferencesEnvelope {
  schemaVersion: number
  revision: number
  updatedAt: string | null
  preferences: GridPreferences | null
}

export interface SaveGridPreferencesRequest {
  schemaVersion: 1
  expectedRevision: number
  preferences: GridPreferences
}

export interface GridViewConfiguration {
  schemaVersion?: number
  filters?: GridFilterEntry[] | null
  filterGroup?: GridFilterGroup | null
  search?: string | null
  sorting?: GridSortEntry[] | null
  groupBy?: string[] | null
  columns?: GridColumnPreference[] | null
  density?: GridDensity | null
  pageSize?: number | null
}

export interface GridView {
  id: number
  tableKey: string
  name: string
  description: string | null
  configuration: GridViewConfiguration
  isDefault: boolean
  isShared: boolean
  isOwner: boolean
  createdAt: string | null
  updatedAt: string | null
}

export interface SaveGridViewRequest {
  name: string
  description?: string | null
  configuration?: GridViewConfiguration | null
  isShared?: boolean
}

export interface GridExportRequest extends Omit<GridQueryRequest, 'groupBy' | 'groupPath'> {
  allFiltered: boolean
  format?: 'csv' | 'xlsx'
}

export interface GridExportResponse {
  requestId: string
  message: string
  downloadUrl: string | null
  fileName: string | null
}

export interface GridExportStatus {
  requestId: string
  status: string
  fileName: string | null
  downloadUrl: string | null
  error: string | null
}

export interface GridColumnPinning {
  left: string[]
  right: string[]
}

export interface GridColumnMetadataOption {
  value: string
  label: string
}

export interface GridColumnMetadata {
  options?: GridColumnMetadataOption[]
  variants?: Record<string, string>
  aggregate?: 'avg' | 'sum' | 'min' | 'max'
  /** Opt-in unique integer or canonical Int64 string identity for selected-row export. */
  selectedExportKey?: boolean
  selectedExportIdentity?: 'safeInteger' | 'int64String'
  [key: string]: unknown
}
