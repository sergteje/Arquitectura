import { RendererRegistry } from './RendererRegistry'
import {
  BooleanRenderer,
  CurrencyRenderer,
  DateRenderer,
  DateTimeRenderer,
  EnumRenderer,
  NumberRenderer,
  StatusRenderer,
  TextRenderer,
} from './builtInRenderers'
import type { GridRenderer } from './types'

export const defaultRendererImplementations: Record<string, GridRenderer> = {
  text: TextRenderer,
  number: NumberRenderer,
  currency: CurrencyRenderer,
  date: DateRenderer,
  datetime: DateTimeRenderer,
  boolean: BooleanRenderer,
  status: StatusRenderer,
  enum: EnumRenderer,
}

export function createRendererRegistry(overrides?: Record<string, GridRenderer>): RendererRegistry {
  return new RendererRegistry({ ...defaultRendererImplementations, ...overrides })
}

export const defaultRendererRegistry = createRendererRegistry()
