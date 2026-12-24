import { createContext, useContext } from 'react'

export interface GridGroupContextValue {
  isCollapsed: (key: string) => boolean
  toggle: (key: string) => void
  hasChildren: (key: string) => boolean
}

const defaultValue: GridGroupContextValue = {
  isCollapsed: () => false,
  toggle: () => {},
  hasChildren: () => false,
}

export const GridGroupContext = createContext<GridGroupContextValue>(defaultValue)

export function useGridGroupContext(): GridGroupContextValue {
  return useContext(GridGroupContext)
}
