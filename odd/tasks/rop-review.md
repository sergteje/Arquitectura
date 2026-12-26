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

## Revisión por operación de ResulTus.Extensions 1.8.0

Contrastado contra `ResulTus.Extensions.xml` incluido en el **paquete publicado** 1.8.0 para net11.0 (no una API de la rama de desarrollo). Revisión transversal de las llamadas y patrones manuales en los 283 C# productivos. Los números son llamadas léxicas, no objetivos de uso; excluyen `Path.Combine` y distinguen `Match` del núcleo Result.

| Familia publicada | Uso / decisión en el candidato final |
| --- | --- |
| `Ensure` / `EnsureAsync` | 101 + 12. Predicados y fábricas diferidos, tier unit/value/typed según contrato. Conserva primer error y orden de permisos. |
| `Bind` / `BindAsync` | 41 + 28. Encadenamiento dependiente, aplanado de `Result<Result<T>>` y efectos SQL; los tokens se pasan en los pasos que los observaban previamente. |
| `Map` / `MapAsync` | 35 + 0. Proyecciones puras en sync, incluido Weather y contexto de organización. No hay necesidad de convertir una proyección pura en async; las operaciones async que devuelven Result requieren Bind. |
| `MapError` / `MapErrorAsync` | 5 + 2. Mapeo deliberado de autenticación/export/worker, sin ocultar permisos o fallos de infraestructura. |
| `Tap` / `TapAsync` | 4 + 2. Dispatch duradero, correlación de auditoría después del éxito, cache de valor sólo en éxito, invalidación después de commit incluso si el cliente se desconecta. |
| `OnSuccess` / `OnSuccessAsync` | Alias de Tap, no se duplica su uso por estilo. |
| `OnFailure` / `OnFailureAsync` | 2 + 1. Log sin payload del outbox y fallo de hint opcional; persistencia asíncrona de un fallo definitivo de render PDF, antes de completar la publicación. No convertir ambiguo resultado de commit en Failed. |
| `Match` (núcleo) / `MatchAsync` | 132 + 0. Match selecciona fronteras asíncronas HTTP/SQL sin fabricar callbacks ni añadir un punto de cancelación antes del error existente. |
| `Recover` / `RecoverAsync` | 2 + 0. Sólo revocación del receptor en una señal opcional (NOT_FOUND/FORBIDDEN de organización) y fallo del hint **posterior al commit**. No recuperar fallos SQL, permisos ajenos ni cancelación. `RecoverAsync<T>` del tier no tipado publicado acepta recuperación que devuelve T, no Result<T>; no permite sustituir de forma segura el fallback global→scoped de export (un error distinto debe propagarse y el fallback también puede fallar). El tier tipado sí tiene overload de Result, pero no se cambia tier artificialmente. |
| `Combine` | 0. Combina dos Results ya calculados y devuelve el primer error. Las validaciones y permisos aquí son ordenados, con etapas dependientes o efectos; evaluar ambas operaciones de forma anticipada cambiaría semántica. Las reglas independientes de campo usan ContractValidator. |
| `Switch` / `SwitchAsync` | 0. En logging terminal con sólo acción de fallo o error tipado posiblemente nulo, el `if` es más claro que una acción de éxito vacía. En los casos que conservan Result y continúan se usa Tap/OnFailure. |
| `Finally` / `FinallyAsync` | 0. Finaliza un Result ya obtenido, no implica garantía si la operación anterior lanza o se cancela. Las garantías de disposal, limpieza, rollback y liberación de leases requieren `using`/`finally` de C#. |
| `ToUnitResult` | 9. Cuando interesa únicamente el outcome y no el valor (auth, recibos, autorización de publicación, Weather). |
| `ToGenericResult` | 2. Puente de dominio hacia el error tipado RequestError, conserva valor/error, sin fabricar infraestructura auxiliar. |
| `ToResult` / `ToNullable` / `ToErrorResult` / `ToException` | 0. Success explícito conserva tipos/intent; convertir fallo a null perdería código, convertir RequestError a Error perdería validación estructurada, convertir errores esperables en excepciones contradice ROP. |

`TapError` no existe en el paquete publicado; el equivalente es `OnFailure`. Los operadores LINQ `Select`/`SelectMany` de la rama de desarrollo no están presentes en 1.8.0 publicado, por lo que no se adoptan. Se conserva el paquete central y su hash, sólo se explicita una referencia adicional en BuildingBlocks.Abstractions para consumir sus operaciones nativas en cache y puente de mediador. Pruebas específicas demuestran recuperación selectiva (errores de BD y NOTIFICATION_NOT_FOUND no se recuperan), éxito nulo no cacheado, fallo concurrente con cancelación sin escritura, invalidación de todas las generaciones tras commit aunque una falle, y conversión tipada fiel del valor/error.

La lista explícita de dependencias permitidas de Abstractions incluye ahora sólo `ResulTus.Extensions` como composición pura adicional. El `.nuspec` publicado de 1.8.0 declara como única dependencia `ResulTus` 1.8.0 en net11.0 (también net8/9/10), sin FrameworkReference ni capa de infraestructura; la versión y hash ya estaban en el lock. La prueba de frontera conserva todos los casos prohibidos y añade un positivo para Extensions y un negativo para Resilience. No se permite todo el prefijo ResulTus ni se relaja ninguna otra frontera.
