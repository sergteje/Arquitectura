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

Estado: pendiente de ejecutar en SQL Server aislado. No se afirma ninguna mejora cuantitativa todavía.

Referencias: [tablas e índices particionados](https://learn.microsoft.com/en-us/sql/relational-databases/partitions/partitioned-tables-and-indexes?view=sql-server-ver17), [memoria en contenedores SQL Server Linux](https://learn.microsoft.com/en-us/sql/linux/configure/performance-best-practices-sql-server-memory).
