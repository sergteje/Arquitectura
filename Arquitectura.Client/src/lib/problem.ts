import { t } from './uiText'

export interface ProblemDetails {
  type?: string
  title?: string
  status?: number
  detail?: string
  code?: string
  traceId?: string
  errors?: Record<string, string[]>
}

// Stable server codes, never translated or inferred by matching English error text.
const problemLabels: Readonly<Record<string, string>> = {
  DATABASE_ERROR: 'No se pudo completar la operación de base de datos.',
  DATABASE_PROCEDURE_MISSING: 'Falta un procedimiento de base de datos necesario.',
  DATABASE_COLUMN_MISSING: 'Falta una columna de base de datos necesaria.',
  DATABASE_OBJECT_MISSING: 'Falta un objeto de base de datos necesario.',
  DATABASE_CONSTRAINT_VIOLATION: 'La operación entra en conflicto con datos existentes.',
  DATABASE_UNAVAILABLE: 'La base de datos no está disponible.',
  DATABASE_TIMEOUT: 'Se agotó el tiempo de la operación de base de datos.',
  DATABASE_DEADLOCK: 'La operación de base de datos se revirtió debido a un bloqueo.',
  DATABASE_PERMISSION_DENIED: 'La base de datos rechazó la operación por falta de permisos.',
  DATABASE_QUERY_INVALID: 'La consulta de base de datos no es válida.',
  DATABASE_DATA_INVALID: 'Los datos proporcionados no son válidos.',
  ORGANIZATION_SCOPE_REQUIRED: 'Selecciona una organización válida.',
  ORGANIZATION_NOT_FOUND: 'La organización no está disponible.',
  ORGANIZATION_FORBIDDEN: 'No tienes permiso para esta acción en la organización.',
  ORGANIZATION_RBAC_TARGET_NOT_FOUND: 'El rol o miembro no está disponible en la organización.',
  ORGANIZATION_RBAC_INVALID: 'Revisa los datos del rol o de la pertenencia.',
  ORGANIZATION_LAST_ADMIN: 'La organización debe conservar un administrador activo.',
  ORGANIZATION_ROLE_NAME_CONFLICT: 'Ya existe un rol con ese nombre en la organización.',
  AUTH_REQUIRED: 'Debes iniciar sesión.',
  VALIDATION_ERROR: 'Revisa los datos introducidos.',
  WEATHERFORECAST_NOT_FOUND: 'No se encontró el pronóstico.',
  TABLE_NOT_FOUND: 'No se encontró la tabla.',
  CONFIG_ERROR: 'No se pudo leer la configuración de la tabla.',
  SAVE_CONFIG_ERROR: 'No se pudo guardar la configuración de la tabla.',
  RESET_CONFIG_ERROR: 'No se pudo restablecer la configuración de la tabla.',
  DATA_ERROR: 'No se pudieron leer los datos de la tabla.',
  GRID_GROUP_LIMIT_EXCEEDED: 'El resultado agrupado es demasiado grande. Ajusta los filtros o reduce el tamaño de página.',
  EXPORT_ERROR: 'No se pudo crear la exportación.',
  INVALID_SORT_COLUMN: 'La columna de ordenación no está permitida.',
  INVALID_FILTER_COLUMN: 'La columna del filtro no está permitida.',
  INVALID_FILTER_OPERATOR: 'El operador no está permitido para esa columna.',
  INVALID_FILTER_VALUE: 'El valor del filtro no es válido.',
  INVALID_TABLE_REQUEST: 'La solicitud de la tabla no es válida.',
  PAGE_SIZE_OUT_OF_RANGE: 'El tamaño de página está fuera del intervalo permitido.',
  INVALID_PREFERENCES: 'Las preferencias no son válidas.',
  PREFERENCES_CONFLICT: 'Las preferencias se modificaron simultáneamente.',
  VIEW_NOT_FOUND: 'No se encontró la vista.',
  INVALID_GROUP_COLUMN: 'La columna de agrupación no está permitida.',
  VIEW_NAME_CONFLICT: 'Ya existe una vista con ese nombre para esta tabla.',
  INVALID_VIEW_CONFIGURATION: 'La configuración de la vista no es válida.',
  EXPORT_NOT_SUPPORTED: 'La exportación no está habilitada para esta tabla.',
  EXPORT_NOT_FOUND: 'No se encontró la exportación.',
  EXPORT_NOT_READY: 'La exportación todavía no está lista.',
  EXPORT_DEFINITION_NOT_FOUND: 'No se encontró la definición de la tabla.',
  EXPORT_REQUEST_INVALID: 'La solicitud de exportación no es válida.',
  EXPORT_DATA_READ_FAILED: 'No se pudieron leer los datos de la exportación.',
  EXPORT_QUOTA_EXCEEDED: 'Se alcanzó el límite de solicitudes de exportación. Inténtalo más tarde.',
  EXPORT_LIMIT_EXCEEDED: 'La exportación supera el límite de filas o de tamaño de archivo.',
  EXPORT_TIMEOUT: 'Se agotó el tiempo de ejecución de la exportación.',
  EXPORT_FAILED: 'No se pudo completar la exportación.',
  AUTH_INVALID_CREDENTIALS: 'El correo electrónico o la contraseña no son correctos.',
  AUTH_ACCOUNT_DISABLED: 'La cuenta está deshabilitada.',
  AUTH_LOOKUP_FAILED: 'No se pudo comprobar la cuenta.',
  AUTH_EMAIL_EXISTS: 'El correo electrónico ya está registrado.',
  AUTH_CREATE_FAILED: 'No se pudo crear la cuenta.',
  AUTH_UPDATE_FAILED: 'No se pudo actualizar la cuenta.',
  AUTH_INVALID_REFRESH_TOKEN: 'La sesión ya no es válida.',
  AUTH_USER_NOT_FOUND: 'No se encontró la cuenta.',
  AUTH_REFRESH_TOKEN_EXPIRED: 'La sesión ha caducado.',
  AUTH_CURRENT_PASSWORD_INCORRECT: 'La contraseña actual no es correcta.',
  AUTH_PASSWORD_UNCHANGED: 'La contraseña nueva debe ser distinta de la actual.',
  AUTH_ACCOUNT_TOKEN_INVALID: 'El enlace no es válido, ha caducado o ya se ha utilizado.',
  AUTH_SESSION_STALE: 'Tu sesión ya no es válida. Vuelve a iniciar sesión.',
  AUTH_LOGOUT_FAILED: 'No se pudo cerrar la sesión.',
  USER_NOT_FOUND: 'No se encontró el usuario.',
  USER_NOT_FOUND_BY_ID: 'No se encontró el usuario.',
}

const statusLabels: Readonly<Record<number, string>> = {
  400: 'Revisa los datos introducidos.',
  401: 'Debes iniciar sesión.',
  403: 'No tienes permiso para esta acción.',
  429: 'Se han realizado demasiadas solicitudes. Inténtalo más tarde.',
}

/** User-facing localized message. The original RFC 9457 document remains available to callers. */
export function problemMessage(problem: ProblemDetails | null | undefined, fallback = t('common.error')): string {
  if (!problem) return fallback
  const code = problem.code
  if (code && Object.prototype.hasOwnProperty.call(problemLabels, code)) return problemLabels[code]
  if (problem.status && Object.prototype.hasOwnProperty.call(statusLabels, problem.status)) return statusLabels[problem.status]
  return code ? `${fallback} (${code})` : fallback
}
