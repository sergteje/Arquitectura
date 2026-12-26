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

## Resultado de la revisión por frontera

- **Auth y Weather:** los handlers ya usan Result/ContractValidator y Bind/Ensure/Map, incluido cambio de contraseña; se mantienen feature switches, formato de hash y parseo. Fallos de inicio/configuración o cancelación no son validaciones de negocio.
- **Solicitudes y organizaciones:** primer tramo corrige composición de actor, alcance, permisos, campos, invitación, inbox, preview/commit e historial. Workflow conserva pasos y separación de funciones; el SP conserva la autoridad última. Segundo tramo simplifica resultados anidados de Dapper (`Bind`), sin dejar de clasificar excepciones ni alterar los códigos SQL.
- **DataTable:** validación previa de preferencias/vistas/export, cardinalidad del resultado, definición/permiso de export y publicación. Se conservan las ramas scoped/global, formato CSV/XLSX, parseo JSON, filtros/árboles, dispatch/lease, selección de estado y limpieza. Los validadores que devuelven `Error?` representan reglas puras (el handler los convierte en el resultado correspondiente); no ganan claridad mediante un Result artificial en cada condición. La señal excepcional al adaptador Hangfire se mantiene donde su contrato `Task` debe registrar un trabajo fallido, no añade excepciones de negocio a los handlers.
- **Documentos/importación/PDF:** las validaciones de cabecera/metadata y definición del snapshot se componen; los lectores conservan `await using`, enumeración incremental y salida terminal. Un `Stream` de BCL no puede devolver un Result; sus excepciones técnicas de límite y validación se traducen en la frontera del lector (LAB-12a). Las operaciones de Hangfire, reclamación de lease y recuperación del archivo conservan sus estados, permiso actual y rollback/cleanup.
- **BuildingBlocks/Host:** los middleware, cache y logging comportan decisiones de protocolo; los `if` de infraestructura, ramas de vida útil, cancelación, `JsonConverter` y configuración obligatoria se conservan. Se reutiliza el Result de `GetJob` para retry/delete del servicio Hangfire, cuyo CAS de estado no cambia.
- Los estados SQL imposibles o proyecciones corruptas se siguen clasificando como fallos de infraestructura; no se convierten en reglas de negocio silenciosas. No se introducen nuevos `throw` para datos inválidos.

La revisión no establece una cuota de eliminación de `if`. El objetivo es que cada error esperado pueda seguir el carril de Result sin repetir lógica de propagación, y que un fallo no ejecute el paso siguiente. Las pruebas ordinarias incluyen casos con errores simultáneos, token cancelado tras fallo y antes de escribir, metadata PDF inválida sin enumerar filas, y exportación no soportada con formato también inválido. SQL/Redis, Hangfire y Playwright se verifican en CI exacta con las coberturas existentes.
