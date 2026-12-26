import { describe, expect, it } from 'vitest'
import { operatorLabel, t, uiLocale } from '@/lib/uiText'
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
