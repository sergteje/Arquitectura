import { t, uiLocale } from './uiText'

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
const problemLabelsEs = {
  LAB_REQUEST_NOT_FOUND: "No se encontró la solicitud.",
  LAB_REQUEST_INVALID: "Revisa los datos de la solicitud.",
  LAB_REQUEST_CONFLICT: "La solicitud ha cambiado o ya no se puede editar. Cierra y vuelve a abrirla.",
  LAB_CUSTOM_FIELD_SCHEMA_CONFLICT: "La configuración de campos cambió o entra en conflicto con datos existentes. Cierra y vuelve a abrir.",
  LAB_CUSTOM_FIELD_INVALID: "Revisa los campos personalizados.",
  LAB_CUSTOM_FIELD_NOT_FOUND: "El campo personalizado no está disponible.",
  LAB_CUSTOM_FIELD_SCHEMA_LIMIT: "Se alcanzó el límite de campos personalizados.",
  LAB_IMPORT_NOT_AVAILABLE: 'El archivo o la vista previa no está disponible.',
  LAB_IMPORT_SNAPSHOT_INVALID: 'La vista previa de importación no es válida.',
  IMPORT_INPUT_INVALID: 'El archivo de importación no es válido.',
  IMPORT_LIMITS_INVALID: 'La configuración de límites de importación no es válida.',
  IMPORT_LIMIT_EXCEEDED: 'El archivo supera los límites de importación.',
  IMPORT_CSV_MALFORMED: 'El archivo CSV no tiene un formato válido.',
  IMPORT_XLSX_MALFORMED: 'El archivo XLSX no tiene un formato válido.',
  IMPORT_XLSX_UNSUPPORTED: 'El archivo XLSX contiene características no compatibles.',
  IMPORT_XLSX_FORMULA: 'No se admiten fórmulas en la importación XLSX.',
  IMPORT_XLSX_CELL_ERROR: 'El archivo XLSX contiene una celda con error.',
  DOCUMENT_INVALID: 'El nombre, tipo, contenido o tamaño del documento no es válido.',
  DOCUMENT_NOT_AVAILABLE: 'El documento no está disponible.',
  DOCUMENT_STORAGE_CONFLICT: 'El identificador de almacenamiento ya está en uso.',
  DOCUMENT_STORAGE_FAILED: 'No se pudo completar la operación de almacenamiento.',
  DOCUMENT_QUOTA: 'Se ha alcanzado el límite de almacenamiento de documentos.',
  LAB_IMPORT_TEMPLATE_INVALID: 'La plantilla de importación no es válida.',
  LAB_IMPORT_EMPTY: 'El archivo no contiene solicitudes.',
  LAB_IMPORT_FILE_UNSUPPORTED: 'El formato del archivo no es compatible.',
  LAB_IMPORT_NOT_COMMITTABLE: 'La vista previa no permite confirmar la importación.',
  LAB_IMPORT_CUSTOM_FIELDS_REQUIRED: 'La plantilla no incluye los campos personalizados obligatorios. Introduce las solicitudes desde el editor.',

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
  ORGANIZATION_INVITATION_NOT_FOUND: 'La invitación no está disponible.',
  ORGANIZATION_INVITATION_INVALID: 'Revisa los datos de la invitación.',
  ORGANIZATION_MEMBER_ALREADY_EXISTS: 'La pertenencia a la organización ya existe.',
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
  AUTH_SESSION_UNAVAILABLE: 'La sesión ya no está disponible.',
  AUTH_SESSION_REQUEST_INVALID: 'La solicitud de revocación no es válida.',
  AUTH_SESSION_REVOCATION_UNEXPECTED: 'No se pudieron revocar las sesiones.',
  AUTH_ACCOUNT_TOKEN_INVALID: 'El enlace no es válido, ha caducado o ya se ha utilizado.',
  AUTH_SESSION_STALE: 'Tu sesión ya no es válida. Vuelve a iniciar sesión.',
  AUTH_LOGOUT_FAILED: 'No se pudo cerrar la sesión.',
  USER_NOT_FOUND: 'No se encontró el usuario.',
  USER_NOT_FOUND_BY_ID: 'No se encontró el usuario.',
} as const

const problemLabelsEn = {
  LAB_REQUEST_NOT_FOUND: "The request was not found.",
  LAB_REQUEST_INVALID: "Check the request data.",
  LAB_REQUEST_CONFLICT: "The request changed or is no longer editable. Close and reopen it.",
  LAB_CUSTOM_FIELD_SCHEMA_CONFLICT: "Field configuration changed or conflicts with existing data. Close and reopen.",
  LAB_CUSTOM_FIELD_INVALID: "Check the custom fields.",
  LAB_CUSTOM_FIELD_NOT_FOUND: "The custom field is unavailable.",
  LAB_CUSTOM_FIELD_SCHEMA_LIMIT: "The custom field limit has been reached.",
  LAB_IMPORT_NOT_AVAILABLE: 'The file or preview is unavailable.',
  LAB_IMPORT_SNAPSHOT_INVALID: 'The import preview is invalid.',
  IMPORT_INPUT_INVALID: 'The import file is invalid.',
  IMPORT_LIMITS_INVALID: 'The import limit configuration is invalid.',
  IMPORT_LIMIT_EXCEEDED: 'The file exceeds the import limits.',
  IMPORT_CSV_MALFORMED: 'The CSV file is malformed.',
  IMPORT_XLSX_MALFORMED: 'The XLSX file is malformed.',
  IMPORT_XLSX_UNSUPPORTED: 'The XLSX file contains unsupported features.',
  IMPORT_XLSX_FORMULA: 'XLSX formulas are not allowed in imports.',
  IMPORT_XLSX_CELL_ERROR: 'The XLSX file contains a cell error.',
  DOCUMENT_INVALID: 'The document filename, type, content or size is invalid.',
  DOCUMENT_NOT_AVAILABLE: 'The document is unavailable.',
  DOCUMENT_STORAGE_CONFLICT: 'The storage identifier is already in use.',
  DOCUMENT_STORAGE_FAILED: 'Could not complete the storage operation.',
  DOCUMENT_QUOTA: 'The document storage limit has been reached.',
  LAB_IMPORT_TEMPLATE_INVALID: 'The import template is invalid.',
  LAB_IMPORT_EMPTY: 'The file contains no requests.',
  LAB_IMPORT_FILE_UNSUPPORTED: 'The file format is not supported.',
  LAB_IMPORT_NOT_COMMITTABLE: 'The preview cannot be committed.',
  LAB_IMPORT_CUSTOM_FIELDS_REQUIRED: 'The template cannot supply required custom fields. Create the requests in the editor.',

  DATABASE_ERROR: 'Could not complete the database operation.',
  DATABASE_PROCEDURE_MISSING: 'A required database procedure is missing.',
  DATABASE_COLUMN_MISSING: 'A required database column is missing.',
  DATABASE_OBJECT_MISSING: 'A required database object is missing.',
  DATABASE_CONSTRAINT_VIOLATION: 'The operation conflicts with existing data.',
  DATABASE_UNAVAILABLE: 'The database is unavailable.',
  DATABASE_TIMEOUT: 'The database operation timed out.',
  DATABASE_DEADLOCK: 'The database operation was rolled back due to a deadlock.',
  DATABASE_PERMISSION_DENIED: 'The database denied the operation.',
  DATABASE_QUERY_INVALID: 'The database query is invalid.',
  DATABASE_DATA_INVALID: 'The supplied data is invalid.',
  AUTH_REQUIRED: 'You must sign in.',
  VALIDATION_ERROR: 'Check the information you entered.',
  WEATHERFORECAST_NOT_FOUND: 'The forecast was not found.',
  TABLE_NOT_FOUND: 'The table was not found.',
  CONFIG_ERROR: 'Could not read the table configuration.',
  SAVE_CONFIG_ERROR: 'Could not save the table configuration.',
  RESET_CONFIG_ERROR: 'Could not reset the table configuration.',
  DATA_ERROR: 'Could not read table data.',
  GRID_GROUP_LIMIT_EXCEEDED: 'The grouped result is too large. Adjust filters or reduce the page size.',
  EXPORT_ERROR: 'Could not create the export.',
  INVALID_SORT_COLUMN: 'The sorting column is not allowed.',
  INVALID_FILTER_COLUMN: 'The filter column is not allowed.',
  INVALID_FILTER_OPERATOR: 'The operator is not allowed for that column.',
  INVALID_FILTER_VALUE: 'The filter value is invalid.',
  INVALID_TABLE_REQUEST: 'The table request is invalid.',
  PAGE_SIZE_OUT_OF_RANGE: 'The page size is outside the allowed range.',
  INVALID_PREFERENCES: 'The preferences are invalid.',
  PREFERENCES_CONFLICT: 'The preferences were modified concurrently.',
  VIEW_NOT_FOUND: 'The view was not found.',
  INVALID_GROUP_COLUMN: 'The grouping column is not allowed.',
  VIEW_NAME_CONFLICT: 'A view with this name already exists for the table.',
  INVALID_VIEW_CONFIGURATION: 'The view configuration is invalid.',
  EXPORT_NOT_SUPPORTED: 'Export is not enabled for this table.',
  EXPORT_NOT_FOUND: 'The export was not found.',
  EXPORT_NOT_READY: 'The export is not ready yet.',
  EXPORT_DEFINITION_NOT_FOUND: 'The table definition was not found.',
  EXPORT_REQUEST_INVALID: 'The export request is invalid.',
  EXPORT_DATA_READ_FAILED: 'Could not read the export data.',
  EXPORT_QUOTA_EXCEEDED: 'The export request limit has been reached. Try again later.',
  EXPORT_LIMIT_EXCEEDED: 'The export exceeds the row or file size limit.',
  EXPORT_TIMEOUT: 'The export timed out.',
  EXPORT_FAILED: 'Could not complete the export.',
  AUTH_INVALID_CREDENTIALS: 'The email address or password is incorrect.',
  AUTH_ACCOUNT_DISABLED: 'The account is disabled.',
  AUTH_LOOKUP_FAILED: 'Could not check the account.',
  AUTH_EMAIL_EXISTS: 'This email address is already registered.',
  AUTH_CREATE_FAILED: 'Could not create the account.',
  AUTH_UPDATE_FAILED: 'Could not update the account.',
  AUTH_INVALID_REFRESH_TOKEN: 'The session is no longer valid.',
  AUTH_USER_NOT_FOUND: 'The account was not found.',
  AUTH_REFRESH_TOKEN_EXPIRED: 'The session has expired.',
  AUTH_LOGOUT_FAILED: 'Could not sign out.',
  USER_NOT_FOUND: 'The user was not found.',
  USER_NOT_FOUND_BY_ID: 'The user was not found.',
  AUTH_CURRENT_PASSWORD_INCORRECT: 'The current password is incorrect.',
  AUTH_PASSWORD_UNCHANGED: 'The new password must be different from the current password.',
  AUTH_SESSION_UNAVAILABLE: 'This session is no longer available.',
  AUTH_SESSION_REQUEST_INVALID: 'This revocation request is invalid.',
  AUTH_SESSION_REVOCATION_UNEXPECTED: 'Could not revoke sessions.',
  AUTH_ACCOUNT_TOKEN_INVALID: 'This link is invalid, expired or has already been used.',
  AUTH_SESSION_STALE: 'Your session is no longer valid. Sign in again.',
  ORGANIZATION_SCOPE_REQUIRED: 'Select a valid organization.',
  ORGANIZATION_NOT_FOUND: 'The organization is unavailable.',
  ORGANIZATION_FORBIDDEN: 'You do not have permission for this action in the organization.',
  ORGANIZATION_RBAC_TARGET_NOT_FOUND: 'The role or member is unavailable.',
  ORGANIZATION_RBAC_INVALID: 'The role or membership request is invalid.',
  ORGANIZATION_LAST_ADMIN: 'The organization must retain an active administrator.',
  ORGANIZATION_ROLE_NAME_CONFLICT: 'A role with that name already exists in the organization.',
  ORGANIZATION_INVITATION_NOT_FOUND: 'The invitation is unavailable.',
  ORGANIZATION_INVITATION_INVALID: 'Check the invitation details.',
  ORGANIZATION_MEMBER_ALREADY_EXISTS: 'The organization membership already exists.',
} satisfies Record<keyof typeof problemLabelsEs, string>

const statusLabelsEs: Readonly<Record<number, string>> = {
  400: 'Revisa los datos introducidos.',
  401: 'Debes iniciar sesión.',
  403: 'No tienes permiso para esta acción.',
  429: 'Se han realizado demasiadas solicitudes. Inténtalo más tarde.',
}

const statusLabelsEn: Readonly<Record<number, string>> = {
  400: 'Check the information you entered.',
  401: 'You must sign in.',
  403: 'You do not have permission for this action.',
  429: 'Too many requests. Try again later.',
}

/** User-facing localized message. The original RFC 9457 document remains available to callers. */
export function problemMessage(problem: ProblemDetails | null | undefined, fallback = t('common.error')): string {
  if (!problem) return fallback
  const problemLabels: Readonly<Record<string, string>> = uiLocale === 'en-US' ? problemLabelsEn : problemLabelsEs
  const statusLabels = uiLocale === 'en-US' ? statusLabelsEn : statusLabelsEs
  const code = problem.code
  if (code && Object.prototype.hasOwnProperty.call(problemLabels, code)) return problemLabels[code]
  if (problem.status && Object.prototype.hasOwnProperty.call(statusLabels, problem.status)) return statusLabels[problem.status]
  return code ? `${fallback} (${code})` : fallback
}

// Re-render cached structured errors against the currently selected language.
export function localizedError(error: unknown, fallback = t('common.error')): string {
  if (typeof error !== 'object' || error === null) return fallback
  const candidate = error as { problem?: ProblemDetails | null; code?: string | null; status?: number | null }
  return problemMessage(candidate.problem ?? { code: candidate.code ?? undefined, status: candidate.status ?? undefined }, fallback)
}

/** Technical detail is never translated and is only shown behind an explicit disclosure. */
export function technicalErrorDetail(error: unknown): string | undefined {
  if (typeof error !== 'object' || error === null) return undefined
  const candidate = error as { problem?: ProblemDetails | null; code?: string | null; message?: string }
  return candidate.problem?.detail ?? candidate.problem?.code ?? candidate.code ?? candidate.message
}
