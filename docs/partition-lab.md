# Laboratorio de particiones por ejercicio fiscal y empresa

Ámbito: issue #250, desarrollo/CI; no se modifica el modelo Weather ni el esquema del futuro ERP. Los scripts están fuera del DACPAC. SQL Server admite una columna de particionado por función nativa. Por tanto, primero se compara una partición por año fiscal con un índice que comienza por empresa (OrganizationId, equivalente a IdCompany) y año, no se introduce una clave compuesta calculada sin evidencia.

## Diseño

- A: tabla sin particionar. B: tabla con particiones RANGE RIGHT por FiscalYear (2020–2029, más extremos vacíos), alineadas en PRIMARY. Mismas columnas, tipos e índices en ambos casos: PK clustered (FiscalYear, OrganizationId, Id), secundario (OrganizationId, FiscalYear, DocumentDate, Id) INCLUDE (State, Amount). No se compara un mal índice con uno bueno.
- Dataset ficticio determinista: 25 empresas, una concentra el 40%, 10 ejercicios, cinco estados, fechas e importes reproducibles. 100k, 1M y 10M por variante, con carga en bloques de 100k. Dos tablas a la vez para medir con el mismo servidor; límite MDF 8 GiB y LOG 2 GiB, SIMPLE, archivos de crecimiento fijo, 2 CPU, contenedor 5 GiB y comprobación de disco. Si no alcanza el espacio, el benchmark falla, no cambia población ni escalas silenciosamente.
- Comprueba COUNT_BIG exacto, distribución, igualdad bidireccional de todas las filas y de los resultados de las seis consultas. También se comprueba que una escritura restringida afecta exactamente a 400 filas por variante y se revierte. Registra filas/páginas por índice y partición y tiempo de inserción (no incluye generación del lote ni checkpoint). Ambos índices se actualizan con FULLSCAN antes de medir.
- Consultas: dos empresas (grande/pequeña) + año; año solo; empresa sola; intervalo de ejercicios agrupado por estado; página keyset estable; actualización selectiva por empresa/año con rollback (la duración de pared incluye el rollback). Mismo texto excepto nombre de tabla, MAXDOP 2. Una ronda de calentamiento con plan real y diez mediciones por consulta/variante, alternando orden. Registra I/O, CPU y tiempo SQL Server, duración de pared en servidor p50/p95 y muestras individuales.
- Planes reales capturados en XML en ronda 0 (RunTimePartitionSummary/PartitionsAccessed). No se presupone que una partición acelere todas las consultas. Deben revisarse accesos a particiones, operadores, lecturas y CPU con la misma igualdad de resultados. La prueba es de caché calentada/compartida, no una prueba fría ni SLA de producción; hardware, versión y digest se guardan. No cambia configuración de ningún SQL Server existente.

## Ejecución

En un host Linux de desarrollo con Docker disponible, espacio libre mínimo de 10 GiB **después** de descargar la imagen y 5 GiB RAM reservables:

```bash
bash Arquitectura.Database/Benchmarks/PartitionLab/run.sh 10000000 /tmp/partition-lab-results
```

El script crea un contenedor SQL Server Developer sin red ni puertos, credenciales aleatorias efímeras, sólo admite conexión desde el contenedor e inicializa una nueva base. Elimina exclusivamente el contenedor creado al finalizar. Para una prueba corta usar 100000 o 1000000. El workflow manual «SQL partition lab» ofrece los tres tamaños, timeout 45 minutos, contents:read; nunca forma parte de CI ordinaria ni usa secretos/producción.

## Criterio de aceptación y evidencia

Guardar el artefacto exacto de ejecución, no sustituir un resultado de 100k por 10M. Adjuntar conteos, sesgo real, uso de disco, tiempos de carga, p50/p95 por consulta y variante, CPU, lecturas lógicas y particiones visitadas. Documentar explícitamente si un caso empeora o no presenta diferencia útil. La clave persistida año+empresa sólo se considerará en otro experimento si las mediciones lo justifican y los costes de mantenimiento/índices resultan aceptables.

## Resultados reales — 27/12/2026

**Run exitoso:** [52034626954](https://github.com/sergteje/Arquitectura/actions/runs/52034626954), commit de ejecución `5df2816295a900734a874fbf922a537c30f7025d`. Se verificó el SHA del archivo ZIP [partition-lab-52034626954-1](https://github.com/sergteje/Arquitectura/actions/runs/52034626954/artifacts/17946086754): `4822072aa6c1f1d7e25e7cdc176ab915f5bbeba5a2c164cb17440ed9409887fa` (55.502 bytes, 10 archivos; expira 10/01/2027). El código SQL y el runner de la entrega son los mismos del commit verificado; sólo se elimina el disparador temporal del workflow y se añaden estos resultados.

SQL Server 2025 17.0.5075.4 Enterprise Developer, CU11-GDR KB5133577, Linux Ubuntu 24.04.5, imagen `mcr.microsoft.com/mssql/server:2025-latest@sha256:8b39805405ae65bd6342cc9e848ee8fe33f7af819b85899654610c368ebfb901`. Runner x86_64, 4 CPU (límite Docker 2), 15.983 MiB RAM (límite Docker 5 GiB, MSSQL_MEMORY_LIMIT_MB=3000), 87.985.688 KiB libres de disco. Configuración de motor: max degree of parallelism=0, max server memory (MB)=2147483647; los límites de contenedor/SQL y MAXDOP 2 de las consultas son independientes.

### Carga y equivalencia

| Filas por variante | A: COUNT_BIG | B: COUNT_BIG | Igualdad total y consultas | INSERT A s (incremental) | INSERT B s (incremental) | KiB reservados A/B (índices) |
| ---: | ---: | ---: | --- | ---: | ---: | --- |
| 100.000 | 100.000 | 100.000 | exacta, 6/6 + escritura | 0,382 | 0,431 | 7.632 / 10.400 |
| 1.000.000 | 1.000.000 | 1.000.000 | exacta, 6/6 + escritura | 6,235 | 8,227 | 113.936 / 124.896 |
| 10.000.000 | 10.000.000 | 10.000.000 | exacta, 6/6 + escritura | 64,129 | 77,878 | 995.024 / 1.072.736 |

Las tres etapas se ejecutaron progresivamente, sin resetear la base. El run confirmó 100k a las 00:56:42 UTC, 1M a las 00:57:10 y 10M a las 01:02:28 (aprox. seis minutos desde el comienzo de la carga). A y B tienen **10 millones cada una: 20 millones de filas físicas**, con todos los registros iguales (EXCEPT bidireccional sobre seis columnas). En B hay 250 pares empresa/año, diez particiones interiores de 1.000.000 cada una y dos vacías. La empresa pesada tiene 4.000.000 filas (400.000 por ejercicio), las otras 24 tienen 200.000 o 300.000 cada una. Se consultó la misma población con y sin particiones; cada actualización restringida afectó exactamente 400 filas antes de rollback.

A 10M, páginas de índices usadas: A 974.416 KiB, B 974.560 KiB (+0,015%). Reservadas: A 995.024 KiB, B 1.072.736 KiB (+7,81% B). Archivos compartidos: MDF 2 GiB, LDF 128 MiB. INSERT acumulado de las tres etapas A 70,746 s / B 86,536 s (+22,3% B); no incluye generación del lote, checkpoint, verificación ni actualización de estadísticas. No hay un supuesto ahorro de espacio o mantenimiento.

### Consultas en 10 millones de filas por variante

Mediciones calientes (una ronda inicial con plan real, diez repeticiones alternando A/B), no resultados de producción ni inferencia estadística con diez muestras. Duración p50/p95 de pared en servidor en ms; IO es mediana de la suma de lecturas lógicas de STATISTICS IO por repetición y CPU es la mediana del primer tiempo de ejecución SQL informado después de la E/S (sin sumar de nuevo estadísticas parent/child de EXEC). Los 140 bloques de repeticiones de la etapa 10M contienen el nombre de la tabla esperada.

| Escenario | A p50/p95 ms | B p50/p95 ms | Lecturas lógicas A/B | CPU mediana ms A/B | Eliminación en B |
| --- | ---: | ---: | ---: | ---: | --- |
| Empresa grande + año | 48,857 / 48,871 | 50,895 / 52,927 | 2.130 / 2.120 | 48,5 / 51 | 1, ID 7 |
| Empresa pequeña + año | 4,078 / 4,082 | 4,076 / 4,081 | 240 / 238 | 4 / 4 | 1, ID 7 |
| Sólo ejercicio | 122,139 / 122,360 | 130,263 / 130,293 | 4.776 / 4.761 | 122 / 127 | 1, ID 7 |
| Sólo empresa grande | 490,608 / 496,550 | 512,969 / 529,784 | 21.259 / 21.290 | 489,5 / 512,5 | 12, IDs 1–12 |
| Rango 2023–2025 agrupado | 114,022 / 153,752 | 146,537 / 150,653 | 14.588 / 14.283 | 222 / 223,5 | Seek IDs 5–7 (*) |
| Página keyset | < resolución / 2,242 | < resolución / < resolución | 7 / 6 | < resolución | 1, ID 7 |
| UPDATE 400 filas + rollback | 8,157 / 12,229 | 10,186 / 12,295 | 3.407 / 2.555 | 5 / 5 | 1, ID 7 (cada operador) |

(*) En el plan batch-mode de rango a 10M, el clustered seek tiene `Partitioned=1`, predicado interno `PtnId1000 GE 5 / LE 7` y rango FiscalYear 2023–2025; leyó 3.000.000 filas reales en dos hilos. No se emite RunTimePartitionSummary para ese operador, por lo que se informa el rango de búsqueda del plan real, no un contador explícito de particiones visitadas. En 100k sí aparece PartitionsAccessed=3. Los otros escenarios usan el contador real de PartitionsAccessed. El 0 medido en keyset significa resolución insuficiente del temporizador, no cero latencia ni mejora demostrada. El log de 1M mezcla stdout/stderr dentro de un plan XML; se verificaron sus dos fragmentos unidos (el plan recuperado es XML válido). Las 14 capturas de 100k y las 14 de 10M son XML válido directamente; los tres logs conservan toda la evidencia.

### Decisión

El particionado por año elimina físicamente las demás particiones en consultas acotadas por ejercicio, pero **no aporta una mejora general de latencia frente a los mismos índices bien ordenados**. Las lecturas de consultas selectivas son parecidas; el UPDATE leyó menos páginas con B, sin mejorar latencia (incluye rollback). B aumentó el coste de INSERT/reserva y la consulta sólo por empresa recorrió las 12 particiones. La opción de clave persistida año+empresa no se justifica por estos resultados.

Para el futuro ERP, partir de índices ajustados a los filtros reales, mantener este benchmark como herramienta de desarrollo y valorar particiones sólo ante un caso de retención/archivo/maintenance de ejercicio demostrado (no se midió SWITCH ni retención). No se cambia Weather ni modelo productivo; no se extrapola al DataGrid/API ni a una carga concurrente. La comparación en CI es una única ejecución controlada, no un SLA, ni una prueba de caché fría.

### Iteraciones de validación

- [52033136951](https://github.com/sergteje/Arquitectura/actions/runs/52033136951): el motor SQL estaba listo a las 00:43:13.47 UTC pero falló el probe original de 3 s. Artefacto 17944857889 (digest `63666d1f20ada1726464e705303ce9aa649fcb20fa81728eef4f1f7d3e808c52`). Se cambió a TCP IPv4 loopback explícito, timeout 15 s, diagnóstico redactado.
- [52034191673](https://github.com/sergteje/Arquitectura/actions/runs/52034191673): el probe pasó al primer intento, CREATE exitoso, la carga no inició por alias SQL reservado OFFSETS. Artefacto 17944519507 (digest `6529e61b756d6311f26e67d324c9c6d56e75f1d6e561f8b30e9b42a2e934f518`). Se corrigió ese alias y revisó la lista oficial de palabras reservadas.
- [52034626954](https://github.com/sergteje/Arquitectura/actions/runs/52034626954): éxito 100k, 1M y 10M; la única evidencia de rendimiento reportada procede de este run. No se repitió la carga pesada al preparar la PR final.

Referencias: [tablas e índices particionados](https://learn.microsoft.com/en-us/sql/relational-databases/partitions/partitioned-tables-and-indexes?view=sql-server-ver17), [memoria en contenedores SQL Server Linux](https://learn.microsoft.com/en-us/sql/linux/configure/performance-best-practices-sql-server-memory).
