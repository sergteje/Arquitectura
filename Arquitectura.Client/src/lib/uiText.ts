// User-facing presentation texts. Protocol IDs and data values stay independent.
import { useSyncExternalStore } from 'react'
import { en } from './uiText.en'
import { es, type UiTextKey } from './uiText.es'

export { es, type UiTextKey } from './uiText.es'

export type UiLocale = 'es-ES' | 'en-US'
export const LANGUAGE_STORAGE_KEY = 'arquitectura-language'
const listeners = new Set<() => void>()
function isLocale(value: unknown): value is UiLocale { return value === 'es-ES' || value === 'en-US' }
function readLocale(): UiLocale {
  try {
    const saved = localStorage.getItem(LANGUAGE_STORAGE_KEY)
    if (isLocale(saved)) return saved
  } catch { /* browser storage unavailable */ }
  return 'es-ES'
}
export let uiLocale: UiLocale = readLocale()
function updateLocale(locale: UiLocale, persist: boolean) {
  if (!isLocale(locale)) return
  if (typeof document !== 'undefined') document.documentElement.lang = locale
  if (persist) {
    try { localStorage.setItem(LANGUAGE_STORAGE_KEY, locale) } catch { /* browser storage unavailable */ }
  }
  if (uiLocale === locale) return
  uiLocale = locale
  listeners.forEach(listener => listener())
}
export function setUiLocale(locale: UiLocale) { updateLocale(locale, true) }
function subscribe(listener: () => void) { listeners.add(listener); return () => { listeners.delete(listener) } }
export function useUiLocale(): UiLocale { return useSyncExternalStore(subscribe, () => uiLocale, () => 'es-ES') }
if (typeof document !== 'undefined') document.documentElement.lang = uiLocale
if (typeof window !== 'undefined') window.addEventListener('storage', event => {
  if (event.key === LANGUAGE_STORAGE_KEY) updateLocale(isLocale(event.newValue) ? event.newValue : 'es-ES', false)
})


export function isUiTextKey(value: string): value is UiTextKey { return Object.prototype.hasOwnProperty.call(es, value) }
export function translate(locale: UiLocale, key: UiTextKey, params: Readonly<Record<string, string | number>> = {}): string {
  const catalog = locale === 'en-US' ? en : es
  const singular = `${key}.one` as UiTextKey
  const message = params.count === 1 && Object.prototype.hasOwnProperty.call(catalog, singular) ? catalog[singular] : catalog[key]
  return message.replace(/\{([a-zA-Z]+)\}/g, (match, name: string) => {
    if (!Object.prototype.hasOwnProperty.call(params, name)) return match
    const value = params[name]
    return typeof value === 'number' ? new Intl.NumberFormat(locale).format(value) : String(value)
  })
}

export function t(key: UiTextKey, params: Readonly<Record<string, string | number>> = {}) {
  return translate(uiLocale, key, params)
}

const operatorsEs: Readonly<Record<string, string>> = {
  equals: 'Igual a', notequals: 'Distinto de', contains: 'Contiene', notcontains: 'No contiene',
  startswith: 'Empieza por', endswith: 'Termina en', greaterthan: 'Mayor que',
  greaterthanorequal: 'Mayor o igual que', greaterthanorequals: 'Mayor o igual que',
  lessthan: 'Menor que', lessthanorequal: 'Menor o igual que', lessthanorequals: 'Menor o igual que',
  before: 'Anterior a', after: 'Posterior a', between: 'Entre', in: 'En la lista', notin: 'Fuera de la lista', isempty: 'Está vacío',
  isnotempty: 'No está vacío', istoday: 'Es hoy', isthismonth: 'Es este mes',
  istrue: 'Es verdadero', isfalse: 'Es falso',
}
const operatorsEn: Readonly<Record<string, string>> = {
  equals: 'Equals', notequals: 'Does not equal', contains: 'Contains', notcontains: 'Does not contain',
  startswith: 'Starts with', endswith: 'Ends with', greaterthan: 'Greater than',
  greaterthanorequal: 'Greater than or equal to', greaterthanorequals: 'Greater than or equal to',
  lessthan: 'Less than', lessthanorequal: 'Less than or equal to', lessthanorequals: 'Less than or equal to',
  before: 'Before', after: 'After', between: 'Between', in: 'In list', notin: 'Not in list',
  isempty: 'Is empty', isnotempty: 'Is not empty', istoday: 'Is today', isthismonth: 'Is this month',
  istrue: 'Is true', isfalse: 'Is false',
}
export function operatorLabel(operator: string): string {
  const operators = uiLocale === 'en-US' ? operatorsEn : operatorsEs
  const id = operator.toLowerCase()
  return Object.prototype.hasOwnProperty.call(operators, id) ? operators[id] : operator
}
