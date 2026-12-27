# Contrato de aceptación de rendimiento y concurrencia

Este documento es una regla de arquitectura para los módulos que nazcan de este laboratorio, incluido el futuro ERP. Complementa las pruebas funcionales, de arquitectura, cobertura y seguridad; **no** implementa el ERP, impone un SLO de producción ni introduce un framework de pruebas paralelo. Los ensayos se ejecutan en desarrollo/CI desechable, con datos ficticios y sin servicios externos.

## Cuándo comprobar qué

En toda PR se conservan las puertas ordinarias de compilación, tests, arquitectura, integración y seguridad. Para cambios que afecten persistencia, consultas, concurrencia, exportaciones, trabajos o una ruta de alto volumen, preparar un baseline y ejecutar los perfiles que cubran su riesgo antes de aceptar el cambio. Las cargas pesadas, el estrés a escala y los ensayos de resistencia se lanzan explícitamente (manual/opt-in), no en cada PR. El plan de pruebas de cada módulo debe justificar los perfiles que no aplican.

| Perfil | Qué demuestra y cuándo aplicarlo |
| --- | --- |
| Smoke | Funcionamiento, permisos, aislamiento y respuestas correctas de rutas esenciales; pequeño, reproducible, antes de cualquier carga. |
| Ramp-up | Evolución de latencia/errores al aumentar usuarios gradualmente; rutas críticas y cambios de acceso a datos. |
| Load | Carga sostenida representativa del uso previsto; registrar concurrencia, ritmo de solicitudes y tiempo reales. |
| Stress | Comportamiento por encima de la carga normal definida para el ensayo; incremento acotado y señal de parada por anomalía. |
| Spike + recovery | Pico repentino y recuperación a carga normal; comprobar que vuelve a responder correctamente y no deja operaciones inconsistentes. |
| Soak | Carga sostenida más larga; detectar degradación temporal, memoria/colas/conexiones y acumulación de errores. Un piloto de minutos no acredita horas de resistencia. |
| Breakpoint | Escalones crecientes y techo de seguridad explícito; registrar primer límite observado (429, anomalía, timeout o degradación acordada) y motivo de parada. Alcanzar el techo sin fallo no demuestra saturación ni capacidad máxima. |
| Mixed | Mezcla de lecturas/escrituras concurrentes con permisos reales, CAS/rowversion, idempotencia/replay y comprobación de persistencia/limpieza; aplicar a operaciones que mutan estado o compiten por los mismos datos. |
| Contención controlada | Dos transacciones reproducibles que generan SQL1205 y verifican víctima/commit/rollback; una prueba independiente de comando SQL bloqueado y timeout, observando la respuesta real de API y estado intacto. No confundir una prueba inducida con un incidente del workload normal. |
| Scale + plan | Volumen físico comprobado, consultas superficiales/profundas, filtros, ordenación, agregaciones, exportaciones y escritura según el módulo. Capturar planes reales y comparar cambios propuestos. |

La guía ejecutable del laboratorio actual es [k6-lab.md](k6-lab.md) y [k6-profiles.md](k6-profiles.md). Los perfiles de Weather son ejemplos verificables, no endpoints/umbrales universales del futuro ERP. El opt-in endurance (#358) combina 15 minutos de lectura y mezcla sostenida/escala acotadas con series temporales reales; no sustituye resistencia de horas bajo carga representativa del ERP.

## Datos representativos y aislamiento

- Antes de probar un módulo con peso de datos, definir empresas y ejercicios fiscales, distribución de cardinalidades (incluidos sesgos, nulos, claves repetidas, periodos activos/históricos), tamaños de payload, acceso frecuente/infrecuente, lectura/escritura y concurrentes reales del escenario. Medir filas por tabla, empresa/ejercicio y buckets relevantes **antes y después**, no confiar en el número solicitado al seed.
- Escalar de forma progresiva a 100.000, 1.000.000 y 10.000.000 filas reales en entidades de alto volumen, con fixture determinista y parámetros versionados; si un módulo requiere otra escala, documentar por qué. No sustituir la prueba HTTP con un benchmark de SQL ni una tabla de 10M por diez millones de solicitudes. Comparar particionamiento, claves/índices, distribución y eliminación de particiones donde aplique.
- Cada operación se ejecuta en su scope de empresa/ejercicio y actor autorizado. Verificar que permisos/aislamiento no se debilitan bajo carga, que no se filtran datos de otra empresa y que el replay con la misma clave produce un efecto persistido único. Para escrituras concurrentes, CAS409 puede ser **esperado y contabilizado**; validar ganador/perdedor, versión/valor y ausencia de escrituras duplicadas o parcialmente confirmadas. Nunca convertir un conflicto inesperado, una denegación incorrecta o una anomalía en éxito del perfil.

## Timeouts, contención y señales de diagnóstico

En las pruebas desechables de SQL Server fijar explícitamente **SQL command timeout = 15 segundos** en la configuración de conexión del Host y comprobar su aplicación efectiva. El cliente HTTP del laboratorio observa **20 segundos** para capturar la respuesta categorizada del servidor, sin igualar ambas duraciones. Este valor es del entorno de prueba, no una orden de cambiar globalmente la configuración de producción; cualquier timeout real del ERP será una decisión de diseño medida. No ocultar problemas con reintentos nuevos, ni interpretar los reintentos existentes como éxito de la primera tentativa.

Separar en el reporte: respuesta válida; denegación esperada; conflicto rowversion409 esperado; 429; 4xx/5xx inesperados; error de transporte; timeout HTTP; SqlClient -2; lock timeout SQL1222; víctima de deadlock SQL1205. Mantener el contrato de error (Result/ROP y ProblemDetails) y no tratar todos como excepción genérica. Un `attention` es cancelación, no prueba de timeout SQL; una respuesta de error no demuestra por sí sola el evento interno.

Capturar por ventana de ensayo y fase:

- p50/p95/p99, máximo, muestras, RPS y VUs/concurrencia, duración real, throughput y categorías de error **por endpoint/etapa**, cuanto corresponda; registrar setup/drain y distinguir tasas agregadas de tasas de fase. Métricas ausentes, muestra insuficiente o captura perdida se etiquetan como tales, no como cero.
- CPU/memoria/disco, cola/bloqueadores y espera actual; deltas SQL de `LCK_M_*`, `PAGEIOLATCH_*`, `WRITELOG`, memory grants y I/O por archivo de datos/log/tempdb (lecturas/escrituras, bytes y stalls). Esperas de instancia y stalls acumulados pueden exceder tiempo de reloj; no atribuirlos automáticamente a una consulta ni extrapolarlos al disco de producción.
- SQL1205/1222, XML de deadlock y pérdidas/truncados XE, -2 del cliente SQL y conteos categóricos de API; conservar únicamente datos sintéticos, categorías y grafos anónimos. No almacenar credenciales, tokens, cuerpos, datos de negocio reales, texto de SQL privado ni logs completos. Observar el estado persistido, rollback y limpieza después de las pruebas. Si sólo se prueba deadlock directo en SQL, no declarar comprobado el camino HTTP.

## Cambios de persistencia: probar antes de adoptar

No añadir índices, particiones ni retocar una USP sólo porque la carga fue lenta. Formular una hipótesis en un issue y realizar una comparación A/B (preferiblemente A/B/A o repeticiones) con la misma consulta, filtros/orden, parámetros, semilla, volumen, recursos, versión y condiciones de caché documentadas. Capturar plan real: operadores, filas estimadas/reales/leídas, lecturas lógicas y físicas, CPU/elapsed de statement y USP, memory grant solicitado/concedido/usado, DOP, spill y tempdb. Medir coste de inserción/actualización/eliminación, mantenimiento, espacio/tamaño del índice y log además de latencia de lectura; comprobar cardinalidad, orden, paginación, COUNT y semántica idénticos. Si la mejora no se sostiene o cambia la semántica, no adoptar el cambio. Mantener experimento, decisión y eventual PR de adopción separados.

Ejemplo de evidencia: el diagnóstico Weather de 10M observó un Sort real con spill a tempdb; la latencia HTTP ordenada se acercó al límite de comando SQL con sólo tres muestras por destino. Es una señal concreta para estudiar índice/USP, no un SLO, una causa universal ni una autorización para cambiar producción. El experimento A/B está separado en [#300](https://github.com/sergteje/Arquitectura/issues/300).

## Seguridad, reproducibilidad y aceptación

1. Predefinir objetivo, perfil, parámetros, escala, criterio de fallo y techo seguro de duración, VUs, disco, memoria/CPU y tiempo de semilla. Correr sólo contra localhost/servicios desechables del job con datos sintéticos, sin telemetría externa ni credenciales reales; parar ante recursos insuficientes, anomalía o pérdida de observabilidad crítica. No reducir silenciosamente filas ni retries/timeout para declarar un resultado verde.
2. Mantener perfiles reutilizables con entrada allowlist (perfil, escala, intensidad/duración acotada, versión del fixture y configuración efectiva observada); scripts de módulo deben reutilizar medición y verificación existentes cuando encaje, sin abstraer anticipadamente casos distintos. Usar k6/Go de procedencia oficial verificada y versiones exactas; comunicar nuevas dependencias y riesgos, sin relajar gates ordinarias.
3. Guardar baseline versionado con SHA de código/fixture, run/job/attempt/artefacto y digest, versiones/runtime/runner/SQL/índices, provisión y tiempos, parámetros y tamaño real, estado de caché conocido, resultados positivos y negativos, límites. Conservar métricas numéricas sanitizadas JSON/CSV y gráficas por destino/fase (incluyendo errores y recursos); distinguir datos derivados de logs de un artefacto íntegro. No mezclar percentiles de ejecuciones distintas ni generar series temporales simuladas.
4. Comparar un cambio con su baseline equivalente y explicar la variación y coste; cuando el entorno o muestra no sea comparable, repetir el ensayo acotado o declarar la limitación. Acordar umbrales por funcionalidad cuando exista una base reproducible y requisito de negocio, no inventar un SLA/SLO del ERP desde el runner. Si falta evidencia, hay regresión de seguridad/semántica, anomalía no explicada o incumplimiento del criterio acordado, bloquear aceptación hasta corregir o registrar decisión explícita.
5. Conservar PR enlazada a issue, revisión y CI real del SHA exacto (incluidas gates existentes); el informe permite repetir la ejecución sin depender de un vídeo ni de resultados manuales no trazables. La ejecución pesada permanece opt-in y no despliega producción.

Stryker.NET es una comprobación **separada** de la fuerza de las aserciones, no rendimiento HTTP/SQL. El piloto [#251](https://github.com/sergteje/Arquitectura/issues/251) es focalizado en lógica pura, aislado, con herramientas/dependencias oficiales exactas y revisión explícita de los riesgos aceptados para ese piloto. Registrar mutantes killed/survived/timeout/no coverage, selección de tests y coste real; no fijar score antes de baseline ni extender una aceptación de riesgo a producción u otras herramientas. Mantener gates existentes.

Relación con el laboratorio: [#290](https://github.com/sergteje/Arquitectura/issues/290) (roadmap), [#291](https://github.com/sergteje/Arquitectura/issues/291) (perfiles, escala y plan), [#292](https://github.com/sergteje/Arquitectura/issues/292) (contención), [#293](https://github.com/sergteje/Arquitectura/issues/293) (mixto) y [#300](https://github.com/sergteje/Arquitectura/issues/300) (A/B).
