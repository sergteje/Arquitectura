# #203 — Revisión transversal de Railway Oriented Programming (ROP)

## Objetivo y alcance

Mantener `Result` y `Result<T>` de ResulTus como vía de errores esperables, sin añadir tipos auxiliares, excepciones de control de flujo ni librerías nuevas. La revisión parte de `67f1403f8a34ab69ba04730c10e334b30f118c24` (LAB-18 integrado), incluyendo módulos, BuildingBlocks, Host, AppHost y ServiceDefaults: 283 ficheros C# productivos, 105 con condicionales `if`, 657 expresiones `if` y 152 con referencias a `Result`/`Error` (inventario léxico orientativo, no indicador de incumplimiento).

## Criterio de implementación

- Una cadena de validaciones sobre el mismo valor se expresa como `Ensure` con predicado y fábrica de error diferidos. La primera infracción mantiene su código y bloquea los pasos siguientes. Un error existente no se vuelve a crear; `Bind` encadena operaciones que devuelven Result y `Map` proyecta únicamente el éxito.
- `Match` es una composición ROP válida para escoger el resultado en una frontera asíncrona o discriminada. No introducir adaptadores para fabricar artificialmente un encadenamiento.
- Preservar el orden de autenticación, identidad positiva, organización, permisos y validación de datos. No reemplazar este orden por un `UserIdResult` que solo comprueba identidad no nula. Las comprobaciones SQL actuales siguen siendo la autoridad de permisos y transacciones.
- Pasar el token del llamador a cada operación. `BindAsync` con token comprueba cancelación antes de obtener el resultado previo; allí donde el contrato anterior devuelve primero el error ya producido, no introducir ese punto extra de cancelación. Conservar comprobaciones de cancelación antes de escrituras y en bucles.
- Retener `if` cuando representa una decisión real (selección del proveedor/formato/grupo, parseo con `out`, estados del trabajo, bucle de streaming, `yield break`, lectura/escritura y liberación de recursos, seguridad de HTTP o recuperación/compensación). Evitar una búsqueda/reemplazo mecánica de `if`. Excepciones inesperadas de runtime, IO/SQL, cancelación y configuración no se convierten en reglas de negocio.
- `ResulTus.Extensions` 1.8.0 ya existía en el grafo y versión central; los proyectos que usan su API pueden referenciarlo explícitamente. Regenerar el lock real y verificar que no cambian versiones ni hashes.

## Entregas

1. Aplicación y dominio de laboratorio: actor/scope, solicitudes e historial, campos personalizados, submit/transición con Workflow, importación privada y permisos secuenciales; organización/RBAC/invitaciones/jobs/inbox; documentos/PDF y DataGrid scoped. Pruebas de fallo temprano, cancelación y ausencia de escrituras; suites de mediador, endpoints y SQL reales.
2. Revisión de infraestructura y DataGrid general: componer guardas y resultados anidados donde reduce propagación manual; conservar decisiones de archivo, enumeradores, trabajos durables y protocolos. Validar todas las correcciones con CI exacta sin reducir cobertura.
