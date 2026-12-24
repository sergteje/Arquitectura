import { createContext, useContext } from 'react'

export interface GridGroupContextValue {
  isCollapsed: (key: string) => boolean
  toggle: (key: string) => void
  hasChildren: (key: string) => boolean
  isLeafExpanded: (key: string) => boolean
  toggleLeaf: (key: string) => void
  isLeafLoading: (key: string) => boolean
}

const defaultValue: GridGroupContextValue = {
  isCollapsed: () => false,
  toggle: () => {},
  hasChildren: () => false,
  isLeafExpanded: () => false,
  toggleLeaf: () => {},
  isLeafLoading: () => false,
}

export const GridGroupContext = createContext<GridGroupContextValue>(defaultValue)

export function useGridGroupContext(): GridGroupContextValue {
  return useContext(GridGroupContext)
}
