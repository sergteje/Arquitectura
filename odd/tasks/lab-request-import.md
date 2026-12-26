# LAB-12 — Importación privada de solicitudes de laboratorio (#160)

## Alcance

Una demostración neutral de solicitudes en borrador, sin ERP. Reutiliza el almacenamiento privado de LAB-10 (#158), las solicitudes LAB-06 (#154), RBAC de organización y los lectores secuenciales de LAB-12a (#169, #178). No incorpora librerías nuevas ni otro sistema de ficheros, ni otra infraestructura genérica de idempotencia.

## Plantilla

CSV UTF-8 (BOM opcional), con coma y reglas RFC4180; o XLSX de datos con una única hoja poblada. Cabecera obligatoria, orden fijo, claves de máquina no traducidas (comparación ordinal insensible a mayúsculas):

```csv
Subject,Notes,Line
Solicitud ficticia 1,"Nota opcional",Primera línea
Solicitud ficticia 2,,Segunda línea
```

Cada fila crea una solicitud independiente en borrador con una línea obligatoria. Subject/Line son texto de 1–200 caracteres tras recortar extremos (advertencia explícita si se normalizan); Notes es texto opcional de hasta 1000 caracteres y se conserva si no es blanco. Las celdas numéricas, fechas y booleanos de Excel no se convierten silenciosamente en texto: deben ser texto explícito, para no perder ceros iniciales ni introducir inferencia cultural. Los textos que empiezan por caracteres típicos de fórmulas se muestran como literales, con advertencia; ninguna fórmula real está permitida. Las defensas de exportación siguen siendo obligatorias.

Límites: tamaño privado máximo 10 MiB, máximo 500 filas de datos (+ cabecera), límites del lector secuencial (16 columnas técnicas para detectar filas con columnas extra, 4.096 caracteres por celda, 65.536 caracteres por registro, ZIP 64 MiB expandido y límites internos). Los límites técnicos/archivo malformado son errores terminales Result, no se presenta ni persiste una vista previa parcial. El límite de columnas de plantilla es exactamente tres; filas ordinarias mal formadas producen errores por fila. Cabecera errónea, fichero vacío, PDF y hoja adicional son errores de archivo.

## Flujo y API

1. Subir CSV/XLSX mediante documento privado autorizado: `POST /api/documents/{organizationId}?fileName=plantilla.csv`, bytes del archivo, MIME correspondiente. El servidor proporciona un GUID opaco, SHA verificado y caducidad; no hay URL pública.
2. `POST /api/organizations/{organizationId}/lab-requests/imports/{documentId}/preview`, sin cuerpo. Devuelve una vista previa inmutable con `previewId`, `sha256Hex`, `expiresAt`, `rows`, `canCommit`, `committedCount`, `committedAt`. Sin escrituras de solicitudes. Las filas contienen `rowNumber`, `worksheet`, `subject`, `notes`, `line` e `issues` con `code`, `field`, `severity` (error o warning). La aplicación traduce los códigos sin ejecutar ni mostrar HTML de los datos. Los valores inválidos que exceden el límite de campo no se amplifican en la respuesta.
3. `POST /api/organizations/{organizationId}/lab-requests/imports/{previewId}/commit`, sin cuerpo: confirmación explícita de la vista persistida por el servidor, no filas del navegador. Éxito 200 con `previewId`, `requestCount`, `committedAt`. Reintentar una misma confirmación autorizada dentro de su vigencia devuelve exactamente el recibo persistido; no vuelve a insertar. Si una fila contiene errores no se admite ninguna: 409 LAB_IMPORT_NOT_COMMITTABLE. El fallo SQL revierte todas las filas y el recibo, permitiendo un reintento explícito tras resolver el fallo.

Códigos de feedback: IMPORT_COLUMN_COUNT (row), IMPORT_TEXT_REQUIRED, IMPORT_TEXT_TYPE, IMPORT_TEXT_LENGTH, IMPORT_WHITESPACE_NORMALIZED e IMPORT_FORMULA_LIKE_LITERAL (subject/notes/line). Result de archivo/plantilla erróneo conserva los códigos IMPORT_* o LAB_IMPORT_TEMPLATE_INVALID/LAB_IMPORT_EMPTY/LAB_IMPORT_FILE_UNSUPPORTED. 404 LAB_IMPORT_NOT_AVAILABLE para fuente/vista ausente, ajena, expirada, borrada o huella distinta; 403 permiso revocado.

## Seguridad y persistencia

- Toda autorización usa el actor firmado, la organización explícita y los permisos actuales requests.read, requests.write, requests.notes.read y documents.read. Antes de leer se comprueban permisos; el lector privado comprueba titular, organización, metadata Ready/no expirada y SHA real de los bytes. Nunca se abre el almacenamiento de bajo nivel desde importación.
- Los SPs verifican todos los permisos, membresía, usuario y organización activos dentro de una transacción serializable, utilizando el mismo bloqueo de fila de organización que las mutaciones RBAC/solicitudes. Orden de bloqueo: organización → documento → vista previa. Se comprueba identidad y SHA del documento, estado Ready y vigencia después de tomar bloqueos; se verifica de nuevo la caducidad antes de grabar recibo. La vista no otorga permisos ni el commit lee datos editable del navegador.
- GUID de vista = GUID privado del documento, una vista por fuente, sin sobrescritura ni ampliación de vigencia. Se guarda la huella y un JSON acotado de filas normalizadas y feedback. Repetir preview devuelve la instantánea persistida; las vistas inválidas permanecen no confirmables. Caducidad heredada del documento y FK ON DELETE CASCADE reutiliza sus cuotas y limpieza; el recibo vive con la fuente. Después de caducidad/borrado, la misma confirmación es no disponible, nunca crea duplicados. Para otro intento intencionado se requiere otro archivo privado.
- Un único SP de confirmación valida la instantánea antes de cualquier escritura, crea cabeceras/una línea por fila, registra un evento de auditoría y outbox por solicitud mediante LAB-09 (#157), y actualiza recibo dentro de la misma transacción; una correlación opaca generada por el servidor vincula el lote sin incluir los valores de las filas. El replay no registra nuevos eventos ni correlación ficticia; no hay commit parcial ni reintento automático de escrituras. No se toca la infraestructura de recibos genéricos LAB-08 (#156), cuya transición submit es una demostración distinta.
- Peticiones de organización ya tienen no-store. Los cuerpos de respuesta privados tampoco se capturan en Development Debug, incluido preview; se conserva auditoría de método/ruta/estado sin valores de filas. Errores SQL se clasifican con códigos seguros, no texto de valores rechazados.

## Evidencia prevista y comprobada

Pruebas del lector con CSV/XLSX reales de SpreadCheetah, mapeo, límites, fallo terminal, cancelación, Result nullable, actor/permiso, handlers y dispatcher concreto generado, contratos HTTP y log privado. AuthLive con SQL/Redis y carpeta privada desechables: fuente ajena/cruce de organización, preview no escribe, repreview inmutable, revocación, expiración/huella/borrado, inhibición ante errores por fila, rollback en segunda línea de solicitudes, auditoría y outbox, exactamente un evento por fila tras commit, confirmación concurrente y repetición autorizada del recibo, limpieza por cascade. Sin producción.

La importación solo expone sus rutas si Documents está habilitado. Con la capacidad desactivada, un comando interno devuelve LAB_IMPORT_NOT_AVAILABLE sin resolver almacenamiento, y el resto de solicitudes sigue operativo.

**Compatibilidad con LAB-16:** la confirmación no comprometida vuelve a comprobar el esquema custom activo bajo el mismo lock de organización. Si existen campos obligatorios que la plantilla fija no puede aportar, responde 409 `LAB_IMPORT_CUSTOM_FIELDS_REQUIRED`, sin insertar solicitudes ni recibo; los campos opcionales pueden faltar. Repetir un recibo autorizado y ya comprometido conserva la respuesta exacta, aunque el esquema haya cambiado.
