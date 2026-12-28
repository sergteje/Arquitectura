# Adjuntos privados y estados operativos

`AttachmentList` recibe metadatos de un ámbito previamente autorizado. No posee
API, caché, URL, almacenamiento ni permisos propios: representa una lista, no un
servicio de documentos. El consumidor debe proporcionar únicamente callbacks
permitidos por el estado del documento y los permisos del ámbito actual; el
servidor revalida cualquier operación. En solo lectura se mantienen las acciones
de lectura permitidas, y se suprime eliminación o reintento; se permite abortar
una transferencia en curso. Deshabilitado bloquea todas las acciones.

El componente muestra nombre, tipo admitido, tamaño localizado, estados textuales
con StatusBadge/InlineFeedback, y progreso nativo accesible. Si la transferencia
no informa porcentaje real, el progreso es indeterminado. Vista previa y
descarga son callbacks; no construye rutas, iframes ni URLs de documentos
privados. El consumidor debe confirmar la eliminación y gestionar foco,
cancelación, error, reintento y cambio de ámbito.

El piloto real reutiliza la lectura y descarga de LabRequestTracePanel con
`useScopedOperation`, `labRequestTraceApi.download`, permisos `documents.read`
y `downloadBlob` existentes. El adjunto vinculado no ofrece eliminación ni
vista previa: no se rompe su trazabilidad y no se abre contenido privado.
No se modifica el transporte, SQL, ni política Documents: hasta 10 MiB,
PDF/CSV/XLSX, nombres validados, permisos revalidados y documentos privados.
El catálogo usa únicamente metadatos ficticios, pasos de transferencia locales
controlables, confirmación sin escritura, y dos ámbitos de ejemplo que reinician
todo el estado al cambiar. No simula una API ni afirma realizar transferencias.
