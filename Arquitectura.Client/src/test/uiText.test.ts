import { gridQueryKeys } from '@/components/data-grid/adapters/query/gridQueryKeys'
import { organizationQueryKey, type OrganizationScope } from '@/components/organizations/organizationScope'
import { parseOrganizationId } from '@/services/organizationsApi'
import { en } from '@/lib/uiText.en'
import { localizedError } from '@/lib/problem'
import { afterEach, describe, expect, it } from 'vitest'
import { es, operatorLabel, setUiLocale, t, uiLocale, translate, LANGUAGE_STORAGE_KEY } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { formatBooleanValue, formatDateValue, formatNumberValue } from '@/components/data-grid/utils/format'

describe('Spanish UI localization', () => {
  it('keeps actionable labels separate from all default API operators', () => {
    const operators = ['equals', 'notEquals', 'contains', 'notContains', 'startsWith', 'endsWith',
      'isEmpty', 'isNotEmpty', 'greaterThan', 'greaterThanOrEqual', 'lessThan', 'lessThanOrEqual',
      'between', 'before', 'after', 'isToday', 'isThisMonth', 'isTrue', 'isFalse', 'in', 'notIn']
    for (const operator of operators) expect(operatorLabel(operator)).not.toBe(operator)
    expect(operatorLabel('greaterThan')).toBe('Mayor que')
    expect(operatorLabel('customOperator')).toBe('customOperator')
    expect(t('grid.selectAllMatching', { count: 15 })).toBe('Seleccionar todas las 15 filas coincidentes')
    expect(t('grid.rows', { count: 1 })).toBe('1 fila')
    expect(t('grid.rows', { count: 2 })).toBe('2 filas')
    expect(operatorLabel('__proto__')).toBe('__proto__')
    expect(t('grid.applyView', { name: 'Vista A {count}' })).toBe('Aplicar vista Vista A {count}')
  })

  it('formats numbers, dates and booleans in Spanish without changing values', () => {
    expect(uiLocale).toBe('es-ES')
    expect(formatNumberValue(1234567.89)).toBe('1.234.567,89')
    expect(formatNumberValue(1234567.89, 'en-US')).toBe('1,234,567.89')
    expect(formatDateValue('2026-12-20T12:00:00')).toBe('20 dic 2026')
    expect(formatBooleanValue(true)).toBe('Sí')
  })

  it('uses stable error codes, not English details, without modifying original problems', () => {
    const problem = { code: 'AUTH_INVALID_CREDENTIALS', status: 401, detail: 'Arbitrary English detail' }
    expect(problemMessage(problem)).toBe('El correo electrónico o la contraseña no son correctos.')
    expect(problem.detail).toBe('Arbitrary English detail')
    expect(problemMessage({ code: 'NEW_CODE', detail: 'Untranslated detail' }, 'No se pudo completar la operación.')).toBe('No se pudo completar la operación. (NEW_CODE)')
  })
})

afterEach(() => setUiLocale('es-ES'))

describe('Spanish and English catalogs', () => {
  it('covers exactly the same typed keys and interpolation placeholders', () => {
    expect(Object.keys(en).sort()).toEqual(Object.keys(es).sort())
    const placeholders = (value: string) => [...value.matchAll(/\{([a-zA-Z]+)\}/g)].map(match => match[1]).sort()
    for (const key of Object.keys(es) as (keyof typeof es)[]) {
      expect(placeholders(en[key]), key).toEqual(placeholders(es[key]))
    }
    expect(translate('en-US', 'grid.rows', { count: 1 })).toBe('1 row')
    expect(translate('en-US', 'grid.rows', { count: 1000 })).toBe('1,000 rows')
  })

  it('persists language, updates HTML lang and localizes numbers, labels and stable codes', () => {
    setUiLocale('en-US')
    expect(uiLocale).toBe('en-US')
    expect(document.documentElement.lang).toBe('en-US')
    expect(localStorage.setItem).toHaveBeenCalledWith(LANGUAGE_STORAGE_KEY, 'en-US')
    expect(t('grid.search')).toBe('Search')
    expect(formatNumberValue(1234567.89)).toBe('1,234,567.89')
    expect(formatBooleanValue(true)).toBe('Yes')
    expect(operatorLabel('greaterThan')).toBe('Greater than')
    expect(operatorLabel('__proto__')).toBe('__proto__')
    const original = { code: 'ORGANIZATION_FORBIDDEN', status: 403, detail: 'Technical detail' }
    expect(problemMessage(original)).toBe('You do not have permission for this action in the organization.')
    expect(original.detail).toBe('Technical detail')
    expect(problemMessage({ code: 'AUTH_PASSWORD_UNCHANGED' })).toBe('The new password must be different from the current password.')
    setUiLocale('es-ES')
    expect(localizedError({ problem: original })).toBe('No tienes permiso para esta acción en la organización.')
    expect(document.documentElement.lang).toBe('es-ES')
  })
})

it('partitions presentation cache keys by language and verified organization and reacts to a storage event', () => {
  const controller = new AbortController()
  const scope: OrganizationScope = {
    organizationId: parseOrganizationId('9007199254740993')!, userId: 7, sessionEpoch: 1, revision: 1,
    permissions: ['requests.read'], signal: controller.signal, isCurrent: () => true,
    assertCurrent: () => undefined, invalidateAccess: () => undefined,
  }
  expect(gridQueryKeys.definition('WeatherForecasts', 'es-ES')).not.toEqual(gridQueryKeys.definition('WeatherForecasts', 'en-US'))
  expect(organizationQueryKey(scope, ['views'], 'es-ES')).not.toEqual(organizationQueryKey(scope, ['views'], 'en-US'))
  expect(organizationQueryKey(scope, ['views'], 'en-US')).not.toEqual(organizationQueryKey({
    ...scope, organizationId: parseOrganizationId('9007199254740994')!,
  }, ['views'], 'en-US'))
  window.dispatchEvent(new StorageEvent('storage', { key: LANGUAGE_STORAGE_KEY, newValue: 'en-US' }))
  expect(t('grid.search')).toBe('Search')
  expect(document.documentElement.lang).toBe('en-US')
})
