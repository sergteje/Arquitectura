# Perfiles HTTP adicionales (#290 / #291)

Manual **k6 disposable HTTP pilot**, perfiles allowlist: pilot (smoke y rampa históricos a 100k), smoke (3 iteraciones/1 VU, incluye CAS/auth/scope), rampup (1→2→5→10→0 en 70s), load (5 VUs 60s), stress (20 VUs 60s), spike (2 VUs 20s, 20 VUs 20s, 2 VUs 20s, fases nombradas; el drenaje de warm/spike hasta 5s puede solaparse, recovery drena hasta 25s), soak (3 VUs 180s; prueba corta, no soak de horas), soak-long (3 VUs 900s, sólo manual explícito), breakpoint (1/2/5/10/20/40 VUs, pasos separados 30s y parada ante 429/anomalía; llegar al techo NO acredita saturación), scale (1 VU 30s, páginas superficiales/profundas), plan (diagnóstico SQL discreto sólo a 10M, no carga HTTP), mixed (lecturas + escrituras aisladas y CAS; opt-in independiente), mixed-long (1M, 300s, 4 lectores, 2 writers de 24 ciclos y CAS de 12, replay concurrente), endurance (matriz fija 100k soak-long / 1M mixed-long / 10M mixed; ignora rows, tres fixtures independientes, sólo explícito), contention (dos pruebas controladas independientes sólo a 100k), all (todos los perfiles HTTP cortos; no plan ni soak-long). 100.000, 1.000.000 y 10.000.000 filas reales en tres instancias desechables independientes; el pilot histórico está limitado a 100k. Ninguna URL externa, telemetría ni nueva dependencia.

El fixture de Weather usa lotes autocommit deterministas de 100.000 y conserva distribución de temperatura/fecha/summary; exige tabla vacía, cuenta exacta total, N/25 temperatura=0 y N/100 null resumen. Base disposable SIMPLE, topes por archivo data 6GiB/log 2GiB, SQL contenedor 2 CPU/6GiB, motor 4GiB; preflight 12 GiB libre/4GiB RAM disponible y cap posterior 2GiB disco, seed timeout540s y job máximo45min. Verificar de nuevo cardinalidad tras las lecturas. El patrón y runner no equivalen a [partición SQL de 10M](partition-lab.md).

Respuesta SQL: `Command Timeout=15` sólo en la connection string del Host de CI; [SqlClient](https://learn.microsoft.com/en-us/sql/connect/ado-net/connection-options) y [Dapper exacto 2.1.100](https://github.com/DapperLib/Dapper/blob/2.1.100/Dapper/CommandDefinition.cs) conservan este default salvo un override explícito (el código runtime no lo hace). k6 HTTP tiene 20s para observar el problema SQL sin confundirlo con timeout de cliente; los reintentos de lecturas ya existentes en la aplicación pueden superar el techo HTTP y se registran como tal. No se añaden retries. Respuesta SQL `DATABASE_TIMEOUT` y `DATABASE_DEADLOCK` se cuentan separadamente de timeout k6 1050, otros transportes, 429, 4xx/5xx y CAS409 esperado. Un 429 en breakpoint es señal de parada, no un éxito funcional; resto de anomalías fallan el perfil. En spike sólo se permite finalizar fases de recuperación con 429 medido, pero el threshold final no lo declara verde.

Cada etapa guarda p50/95/99 y conteos/RPS por endpoint del summary k6 (rate de submétricas sobre duración de prueba, no inferir RPS de una fase corta sin su ventana), un muestreo de host/SQL CPU/memoria/disco/bloqueadores, snapshots antes/después más drenaje 2s de DMV waits/IO virtual file stats por archivo y XE ring (XML deadlock, 1205/1222, attention). Sanitizamos grafos a nodos/aristas anónimos sin SQL text, bodies, usuario ni token. Registros de API: conteos categóricos de líneas -2/1205/1222 y códigos, no incidentes únicos ni log completo. `attention` es cancelación, no prueba de timeout SQL; -2 es del cliente SQL. Ring truncado/dropped/ausente o captura fallida no significa cero. No se extrapola al entorno laboral ni producción. La duración real incluye setup/drain; no imponer SLO sin baseline comparable. Prueba específica de contención y job mixto se enlazan por #292/#293.


### Primera prueba (evidencia antes de repetir diagnóstico)
[Run 52085067440](https://github.com/sergteje/Arquitectura/actions/runs/52085067440), commit `c2a002efa88c840debaab470d892eea68b9a7f79`. Los jobs 1M y 10M verificaron total/distribución antes y después y k6 salió 0, pero el wrapper buscó un nombre de summary distinto al producido; el workflow quedó rojo. ZIPs seguros comprobados con SHA256 y CRC: 1M `17966771135` / `569477224c5f8da568a7ccd59cd0ad4a73c1e5a37a9e6645ddba897cd72ab198`; 10M `17966372683` / `1e15877208792ab2806d763e5f82011d6ba58533b6cfe73a0c8eed0d459be2c6`. Se corrigió el nombre y separación de capturas DMV/XE; en esta ejecución ambas capturas SQL quedaron no disponibles (no afirmar ausencia de deadlocks/locks). Las respuestas y logs categóricos no registraron 429, 4xx/5xx inesperados, client timeout, SQL_TIMEOUT o SQL_DEADLOCK; puede haber eventos internos no observados. 1M: 32,14s, 20 iteraciones, 62 HTTP/62 checks, 20 muestras por endpoint. 10M: 38,22s, 3 iteraciones, 11 HTTP/11 checks, sólo 3 muestras por endpoint; no considerar p95/p99 como estimaciones robustas.

| Filas | Weather p50/95/99 ms | Grid sort p50/95/99 ms | Grid filter p50/95/99 ms |
|---:|---:|---:|---:|
| 1M | 2,62 / 114,91 / 254,11 | 829,15 / 1280,70 / 1714,08 | 91,42 / 144,13 / 169,93 |
| 10M | 310,44 / 428,75 / 439,27 | 10088,75 / 12895,87 / 13145,39 | 587,61 / 600,25 / 601,37 |

10M Grid sorted máximo observado 13207,77ms (cerca del timeout SQL 15s; no demuestra saturación). CPU SQL máximo muestreado 1M 153,18%; 10M 197,88% de techo contenedor 2 CPU, memoria máxima 892,6MiB/2,159GiB de 6GiB. Bloqueo DB 0 en los instantes de muestreo; no extrapolar al intervalo completo. Disco disponible después del seed 85.881.996/85.100.712 KiB, sin alcanzar cap. Sin cambios SQL de aplicación.

100k del primer run: ZIP `17966233157` SHA256 `951f54db846bd5a7fa1e4155eeff8f63be64dd67a8faebb9eedfcbf6223f2a75`, CRC verificado. k6 salió 0 en todos los perfiles efectivamente ejecutados: smoke 1,30s/19 peticiones; rampup 70,53s/1220; load 60,65s/1253 (20,66 RPS); stress 61,16s/2096 (34,27 RPS); spike 60,57s/1121 (p95 sort warm 111ms, peak 1420ms, recovery 119ms); soak 180,30s/2612; scale 30,06s/158; breakpoint paso 1 VU 30,51s/164. El wrapper detuvo el breakpoint tras paso 1 por el nombre del archivo; no se alcanzó el techo ni saturación. 0 respuestas HTTP anómalas según métricas, sin evidencia XE/DMV. Un nuevo run corrige el diagnóstico.


### Revalidación V2 y diagnóstico V3/V4

[V2 run 52086656950](https://github.com/sergteje/Arquitectura/actions/runs/52086656950), commit `258725bf288f843e62d48c226a5c79fd2aa38230`, dos jobs scale verdes: ZIP 1M `17967480600` SHA256 `a8821deda96e37149ff3460303301b8c926a11eb2dc8ed14b2553955ed542ab5`, 10M `17966278803` SHA256 `4adbaa08acc5c34170dfac2d7b60010b9d1212d57982206f0aa230f7867bc6a8`. En 100k todos los perfiles y el breakpoint 1/2/5/10/20/40 pasaron k6; el run global falló sólo al publicar el artefacto (CreateArtifact ETIMEDOUT), se conservaron los summaries/CSV numéricos de los [logs exactos job 161055825260](https://github.com/sergteje/Arquitectura/actions/runs/52086656950/job/161055825260). No se afirma ZIP. El XE quedó no disponible por Msg1934 (opciones SET de XML); los DMV del archivo DB y waits sí se capturaron.

| Perfil 100k V2 | Duración s | HTTP | RPS medio | p95 sort ms |
| --- | ---: | ---: | ---: | ---: |
| Smoke | 0,96 | 19 | 19,89 | véase log exacto |
| Rampup | 70,09 | 1.340 | 19,12 | 342,32 |
| Load | 60,33 | 1.433 | 23,75 | 193,70 |
| Stress | 60,95 | 2.897 | 47,53 | 903,59 |
| Spike | 60,35 | 1.391 | 23,05 | fase pico 893,57 |
| Soak | 180,57 | 2.714 | 15,03 | 92,32 |
| Scale | 30,16 | 164 | 5,44 | 51,77 |

Todos los checks de esta tabla y de los seis pasos siguientes superados, 0 429/4xx/5xx inesperados, client timeout, SQL timeout/deadlock HTTP. No asumir cero XE cuando no se capturó.

| VUs de breakpoint | V2 RPS | V2 p95 orden ms | V4 RPS | V4 p95 orden ms |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 5,54 | 36,08 | 5,45 | 45,17 |
| 2 | 10,62 | 58,05 | 10,64 | 60,21 |
| 5 | 21,91 | 212,32 | 24,97 | 170,01 |
| 10 | 34,93 | 421,99 | 35,83 | 391,42 |
| 20 | 46,15 | 908,91 | 48,89 | 899,62 |
| 40 | 53,67 | 1964,08 | 52,53 | 2269,96 |

V4 [run 52089042812](https://github.com/sergteje/Arquitectura/actions/runs/52089042812), commit `8dff595b838ad8a514ce55e399732f06c659d54b`, breakpoint 100k ZIP `17967374197` SHA256 `6791c821876186be3d31034a815332c77b81fbf0f9d8fb16efa5b0807c16c09f`, SHA/CRC verificados, seis pasos exit0, XE antes/después completo en todos (eventCount/total/dropped/truncated0, deadlock1205/lock1222/attention0), cero anomalías HTTP. A 40 VUs 1.616 HTTP/1.616 checks, p99 sort3.940ms, máx4.590ms (538 muestras sort). Alcanzar techo no acredita saturación ni capacidad. El mismo job tenía una prueba controlada separada de #292 que no completó la barrera previa; no se declara un deadlock por ese fallo. El perfil breakpoint sí completó las seis etapas y el ZIP lo prueba.

[V3 run 52088068379](https://github.com/sergteje/Arquitectura/actions/runs/52088068379), commit `c6e3a035cc8d189fbb8205b5dd44b3f47cea2191`: tras corregir SET options de XML, stress100k y scale10M con XE completo 0 eventos/pérdidas/truncado, perf deadlock Δ0, cero timeouts/client/SQL HTTP. ZIPs100k `17967787148` SHA256 `1e2cbebbd3fec3669c318e8c98448cd109e9e7826c274eed06daae98e880da55`, 10M `17966868782` SHA256 `5a9be11d8708283c82dd29c85c9b9f154ad41d331fcae41368a92ecbea7d05cc`, verificados. El control separado #292 no produjo la barrera; no es prueba de deadlock. Seed exacto 10M en 26,765s y 100k en 0,898s, sólo este runner. 10M escala 35,10s, máximo sort12.361ms (N=3, p95/p99 no robustos); DB data-file read1/64KiB stall1ms, DB log85 writes stall248ms (avg2,92ms). **Tempdb** data-file agregado 39.764 escrituras, 2.604.515.328 bytes (2,43GiB), stall7.403.475ms acumulados, media186,19ms/escritura. En stress100k 293 escrituras ~19MiB, stall298ms, media1,02ms; perfiles diferentes. SQL waits PAGEIOLATCH/WRITELOG son de instancia, stalls de I/O concurrentes no son tiempo de reloj. No inferir causalidad en producción.

### Diagnóstico de plan real, sin optimizar todavía

V4 discreto `plan` 10M, [ZIP 17968256800](https://github.com/sergteje/Arquitectura/actions/runs/52089042812/artifacts/17968256800) SHA256 `05351c6e8128d83ab7edaa638b2b93b06887990ef3fcadb7b43f17f53039faba`, verificado. `STATISTICS XML/IO/TIME` con los mismos parámetros reales: page1000,size20, TemperatureC ASC + Id estable, y filtro TemperatureC=0 orden Id. Consulta SQL diagnóstica separada con techo sqlcmd25s (no cambia SQL command timeout15 del API). SQL exacto, tabla sintética, no modifica índices o SP. Plan de ordenación:
- Clustered Index Scan: 10.000.000 filas leídas,109.158 logical reads, Sort node2 DOP4 y **SpillToTempDb Level1, 4 hilos derramados**. XML SortSpillDetails WritesToTempDb=105.975, ReadsFromTempDb=105.975 (contadores de plan), grant operador636.992KiB. Query grant637.400KiB,max usado637.376KiB vs desired10.887.392KiB, grant wait0. Elapsed statement12.835 ms (12,835s); full SP13.197 ms. COUNT separado scan 10M/110.452 logical reads, sin spill.
- Filtro orden Id page1000: scan 500.000 filas/5.459 logical reads, grant0, sin spill. COUNT separado scan10M→400.000; full SP593ms.
- Referencia de [benchmark SQL anterior](grid-benchmark.md) en master7d2c44aa, run52079143885: artefactos100k17964196022 y250k17963078825 ZIP SHA/CRC verificados. Page991,size100 (parámetros distintos), scan 100k/250k, 1.142/2.859 reads, grants22.240/64.640KiB, usados12.728/31.216KiB, DOP4, ningún spill warning en statement ordenado. No extrapolar tiempos de esos planes.

El spill de ordenación 10M está demostrado y es coherente con la presión TempDB observada en otro run, pero no se atribuyen todas las escrituras ni la lentitud del disco de producción a ese plan. La tabla real sólo tiene PK clustered Id; la consulta ordena por Temperatura+Id. Cualquier optimización de índices/paginación debe medirse y discutirse aparte; no se cambia aquí.

### Salidas del workflow

Por perfil/fase/endpoint: summary JSON allowlist, CSV con p50/95/99, muestras, RPS de run, VUs asignados y activos, anomalías cuando se muestrean; valores nulos no son cero. Provenance manifest SHA/run/attempt/rows/profile/15s SQL/20s HTTP; auditoría k6 y SHA binario. Snapshots DMV esperas y archivos de DB+tempdb, deltas read/write bytes/stall/media (n/a con cero IO), XE counts/drop/truncado y aristas anónimas si aparecen; muestreo host/SQL CPU/memoria/disco/bloqueadores en tiempo real (ticks CPU permiten calcular deltas). Sin raw request/response/auth/log SQL; el plan discreto conserva SQL conocido y filas sintéticas del fixture, sólo en artefacto temporal. Perfil soak-long 15min es opt-in y no se ejecutó en prueba corta. No se declaran SLOs ni curvas sintéticas. Mixed (#293) y contención (#292) son opciones manuales independientes, no se incluyen en all.


### Carga mixta (opt-in `mixed`, #293)

Prueba acotada (4 lectores durante 30s + 2 escritores de 8 ciclos cada uno + 1 VU CAS de 3 ciclos). Weather: crea/lee fresh/actualiza con rowversion/lee fresh/borrado por versión/ausencia fresh; CAS dos PUT concurrentes sobre la misma versión exige exactamente ganador 200 y perdedor 409 `WEATHERFORECAST_CONFLICT`, no se reintenta a ciegas. Sólo filas sintéticas propias con marcador, temperaturas negativas fuera del bucket 0; hasta tres transitorias, total de lectura entre N y N+3, filtro Grid TemperatureC=0 exacto N/25. Prueba org permitida y denegada con sesión real, creación de una solicitud sintética, submit y replay explícito con la misma clave/version inicial; exige el mismo recibo y un solo evento de submit, no afirma idempotencia para Weather. Un rol y datos mínimos dedicados, limpieza SQL por identidad exacta aun si falla el perfil; verifica cardinalidad final y ausencia de marcadores. Cero 429/transportes/4xx/5xx inesperados son gates, CAS409 esperado distinto de SQL1205. `all` no incluye mixed.

[Prueba real 52086808558](https://github.com/sergteje/Arquitectura/actions/runs/52086808558), SHA `a1014b8912b110e075779441e824f8688997d62c`, artefacto [17967056599](https://github.com/sergteje/Arquitectura/actions/runs/52086808558/artifacts/17967056599) SHA256 `fab2f92529617b43e20614cb2330387bba7608e3c2f2bfc695f7a4eafb49c788` (CRC y hash verificados). 100k: 31,43s, 884 HTTP, 28,13 RPS medio, 903/903 checks, máximo 7 VU, 316 ciclos lectura, 16 escritores completos, 3 CAS/3 conflictos esperados, 19 Weather fixture eliminados, 7 lecturas observaron filas transitorias dentro de límites, 1 replay idempotency exacto. SQL: 1/1/1/1 solicitud/submit/evento/recibo, final 100.000/4.000; sin 429, 4xx/5xx inesperado, timeout cliente, transportes ni SQL timeout/deadlock **HTTP**. El wrapper combinado quedó rojo por el control de contención separado; XE Msg1934 no disponible en esta ejecución (no se afirma ausencia de deadlocks internos). El perfil mixed y la limpieza sí pasaron. Runner común posterior corrige opciones SET XML, sin cambiar script mixed probado.

| Destino | Muestras | p50/p95/p99 ms |
| --- | ---: | ---: |
| Weather página | 316 | 1,77 / 22,40 / 183,26 |
| Grid filtro TemperatureC=0 | 316 | 17,98 / 33,44 / 105,14 |
| Weather create | 16 | 4,87 / 105,39 / 162,40 |
| Weather update | 16 | 3,53 / 12,36 / 13,71 |
| Weather delete | 16 | 2,82 / 18,67 / 45,60 |
| CAS contender (200/409 conjunto) | 6 | 5,50 / 357,83 / 432,49 |

N pequeños para escrituras/CAS: no inferir SLO o percentiles robustos; idempotency tiene una muestra por endpoint. El perfil permite 100k, 1M y 10M en CI desechable; esta evidencia sólo corresponde a 100k, no acredita rendimiento de los otros tamaños.


### Contención controlada (opt-in `contention`, #292)

Sólo 100k para no confundir contención inducida y tamaño de datos; dos procesos independientes, cada uno con su propio resultado y cleanup. Aunque falle deadlock se ejecuta timeout y el job refleja cualquier fallo. SQL15s y HTTP20s son únicamente de CI; no hay cambios de timeout/runtime productivo ni retries.

1. **SQL directo 1205**: dos sesiones SQL reales, dos filas PK sintéticas de una tabla efímera, cada una escribe su primera fila y señaliza una fila propia en una segunda tabla efímera. Lectura dirty de la señal del peer únicamente para rendezvous de la prueba, nunca datos de negocio. Se intenta la segunda fila en orden contrario después de las dos primeras escrituras. Se exige víctima LOW 1205, superviviente HIGH/commit, rollback de víctima y de su señal, ambas filas con 20 exacto, señal de superviviente=1, grafo nuevo `system_health` con dos procesos/dos recursos de clave de la tabla y SPID víctima coincidente. Se eliminan ambas tablas. No es una prueba de mapping HTTP del deadlock ni equivale a CAS409.
2. **Timeout SQL por API**: el API crea una Weather sintética, una sesión SQL identificable efectúa escritura no confirmada sobre esa fila y entra en WAITFOR, el API lanza un único PUT con la versión original. Se observa sesión HTTP/SQL realmente bloqueada por la sesión de test, se exige número SQL -2 en log categórico, HTTP504 `DATABASE_TIMEOUT` recibido en 14–20s, rollback del bloqueador y GET fresh con versión y valor originales; luego se borra y verifica 404. Distinto del timeout HTTP cliente, SQL1222 y CAS409. No se publica raw log, sesión ni token.

[Prueba final 52090610572](https://github.com/sergteje/Arquitectura/actions/runs/52090610572), SHA `67153c4f006d4e030b3ec2c562e799ede70d5147`, [artefacto 17968222607](https://github.com/sergteje/Arquitectura/actions/runs/52090610572/artifacts/17968222607), SHA256 `2a494aae1fd37d4702e8c7d2ac4861ce6c7e9b5ddd634bbb36ed3b1ee3bc06e0`, CRC/hash verificados, ambos jobs verdes. `sql-deadlock.json`: 1205, 1 víctima + 1 commit, rollback/rollback barrera true, grafo 2 procesos/2 recursos clave de fixture, víctima coincidente, httpPath=false. `sql-timeout.json`: -2/504/DATABASE_TIMEOUT, 15,032794s, espera `LCK_M_U`, 1 ocurrencia SQL number en log, 1 request, versión/valor sin cambio, cleanup true.

Los intentos previos de barrera DMV y sesiones por pipes no acreditaron contención; se falló sin contabilizar falsos deadlocks. Aquí se usa el rendezvous de tabla separado y se valida el grafo auténtico; no se repiten las cargas ni se extrapola causalidad al disco de producción. Ambos resultados son controlados por locks; los stalls/IO de escenarios normales se documentan aparte.


### Resistencia prolongada y mezcla sostenida (#358)

El selector manual `endurance` ejecuta exactamente tres jobs desechables independientes: 100k soak-long (900s, 3 lectores), 1M mixed-long (300s, 4 lectores y 2 escritores de 24 ciclos, CAS de 12), 10M mixed original (30s, 4 lectores, 2 escritores×8 y CAS3). En mixed-long el replay de idempotencia se ejecuta en un VU separado desde 60s durante carga activa, no únicamente en setup; exactamente un recibo y evento comprobados vía SQL. Pacing writers10s/CAS20s, límite360s+grace60s; sólo 3 Weather transitorias, sin cambios de runtime. Los ensayos 100k y 1M no demuestran resistencia de 10M. El parámetro rows no afecta endurance; mixed-long individual requiere 1M. El límite original de job45min, fixture/host/SQL, timeouts SQL15/API20, preflight y disco final permanecen; cap adicional de stream privado256MiB y memoria host disponible512MiB durante estos perfiles, techo k6 1100s. El índice estrecho adoptado se verifica por nombre, orden de claves y activo tras DACPAC/seed.

Además de los summaries y snapshots existentes, capturamos los puntos k6 en archivo privado temporal, `WeatherTimeSeries.cs` (C# file-based, SDK del repo, sin paquetes nuevos) reconstruye únicamente muestras HTTP (duración/status/endpoint/escenario/código numérico) y contadores allowlist, reconciliando count exacto contra el summary. Nunca se conserva el stream bruto; CSV crudos sanitizados, ventanas 60s (10s mixed corto) y gráficos SVG derivados. Ventanas desde launch UTC, incluyen setup y drain en el eje, pero el cálculo de RPS por ventana excluye setup/teardown; ventana final acotada al fin observado, no una tasa fija por fase. p99 con pocas muestras no es robusto; no se mezclan percentiles entre jobs. Recursos: muestras CPU/memoria/disco/bloqueadores, snapshots SQL antes/después más aproximadamente cada minuto y deltas por intervalo real de espera/I/O de DB, log y tempdb. Captura XE completa requerida para estos perfiles; pérdida/truncado/ausencia no se declara cero, deadlock/1222 inesperado falla. Attention es cancelación, no prueba de timeout.

No se impone SLO ni extrapola a producción, no se afirma comparación A/B con ensayos preíndice. Prueba real [52148542161](https://github.com/sergteje/Arquitectura/actions/runs/52148542161), head `daef9aa30c1669587568808d4e3e906ba9e5d9e7`, base `95f004143c88d65d9739569b1f87f535e405d16a`. Los cuatro jobs concluyeron success. ZIP SHA256/CRC y cardinalidad/distribución exacta antes/después, índice TemperatureC ASC,Id ASC activo, SDK y auditoría k6/Go verificados. Los CSV sanitizados, SVG y resúmenes numéricos permiten reproducir cada tendencia.

| Fixture / perfil | s reales | HTTP | RPS medio | Checks Pass | p50/95/99 HTTP ms (global) |
| --- | ---: | ---: | ---: | ---: | --- |
| 100k soak-long | 900,741 | 15.725 | 17,46 | 15.725 | 2,90 / 11,14 / 14,97 |
| 1M mixed-long | 300,612 | 8.162 | 27,15 | 8.222 | 2,80 / 42,98 / 98,41 |
| 10M mixed | 30,994 | 604 | 19,49 | 623 | 22,95 / 755,23 / 897,39 |

| Perfil | Weather página p50/95/99 ms | Grid filtrado p50/95/99 ms | Grid orden / mixed-update p50/95/99 ms |
| --- | --- | --- | --- |
| 100k soak-long (5.241 muestras/ruta) | 1,44 / 2,40 / 4,52 | 2,85 / 5,97 / 8,08 | orden 8,88 / 13,59 / 19,98 |
| 1M (3.244 lecturas/ruta; 48 updates) | 1,64 / 79,49 / 105,41 | 6,19 / 10,98 / 20,38 | update 2,35 / 6,73 / 39,06 |
| 10M (200 lecturas/ruta; 16 updates) | 1,43 / 849,73 / 939,01 | 25,47 / 154,57 / 365,52 | update 73,15 / 265,78 / 548,48 |

- **100k**: 15 ventanas completas de 60s, 346–351 muestras/ruta/ventana (5,77–5,85 RPS/ruta), p95 Grid orden 9,82–15,62ms, última completa11,51ms; sin deterioro sostenido observado. La ventana residual de 0,74s tiene sólo tres muestras/ruta; no compararla como un minuto. 147 muestras de recursos, 16 snapshots SQL completos; CPU SQL máximo muestreado50,71%, memoria675→1010MiB, memoria host disponible creció; disco libre mínimo85.069.920KiB; cero bloqueadores en muestras.
- **1M**: cuatro primeras ventanas cada una 12 ciclos writer +3 CAS exitosos, Weather p95 91,58/82,91/75,66/85,17ms y grid 12,28/10,50/10,54/12,44ms; 636–648 lecturas/ruta por ventana. Quinta ventana ya sin nuevos ciclos de escritura, Weather p95 2,68ms, no comparación idéntica (caché/mezcla). 3.244 lecturas, 48 writers +12 CAS409 esperados, 60/60 limpias, 11 lecturas observan transitorias; replay se ejecutó durante ventana de 60s y SQL comprobó exactamente una solicitud/submit/evento/recibo. 49 muestras/6 snapshots SQL, CPU máximo90,64%, memoria790→981MiB, cero bloqueadores muestreados.
- **10M**: 200 lecturas/ruta, 16 writers +3 CAS409 esperados, 19/19 limpias, cuatro lecturas observan transitorias, replay verificado en setup y SQL exacto 1/1/1/1. Ventanas 10s con p95 Weather1124/775/1,82ms, coinciden calentamiento y fin de escrituras; no prueba causal de índice. CPU máximo171,04% sobre 2CPU, memoria1709→1750MiB, cinco muestras/2 snapshots, cero bloqueadores muestreados. Es prueba mixta acotada, no saturación ni 15min a 10M.

En todas las pruebas: cero 429/4xx/5xx inesperados, error transporte, timeout HTTP y DATABASE_TIMEOUT/DEADLOCK; SQL -2/1205/1222 categorías log0, delta deadlock0, XE ring completo con cero dropped/truncated/deadlock/error1205/error1222/attention. CAS409 esperado no se cuenta como fallo. Cardinalidades finales100k/1M/10M exactas, cero bucket4000/40000/400000; sin marcadores Weather ni solicitudes transitorias.

| Perfil | DB log writes / bytes / stall ms | TempDB data writes / bytes / stall ms | TempDB log writes / bytes / stall ms | LCK_M / PAGEIOLATCH / WRITELOG ms |
| --- | --- | --- | --- | --- |
| 100k | 288 / 1.454.080 / 136 | 5 / 40.960 / 2 | 211 / 11.776.000 / 130 | 1 / 10 / 180 |
| 1M | 612 / 3.186.688 / 148 | 2 / 16.384 / 0 | 79 / 4.440.064 / 57 | 143 / 10 / 562 |
| 10M | 498 / 2.605.056 / 452 | 0 / 0 / 0 | 16 / 983.040 / 46 | 145 / 8 / 1542 |

Deltas de instancia incluyen trabajo concurrente/de fondo y el drenaje de2s, no tiempo de reloj ni inferencia de causalidad o disco productivo. N reducido para CAS p95/99. Los niveles representan cargas, escalas y duraciones distintas, no una comparación A/B.

Artefactos verificados y grafos/CSV: [100k 17992092236](https://github.com/sergteje/Arquitectura/actions/runs/52148542161/artifacts/17992092236) SHA256 `0f62193f8d3873cde26043843913db17164650e27310749cd1aab17aca5cabb1`; [1M 17992745465](https://github.com/sergteje/Arquitectura/actions/runs/52148542161/artifacts/17992745465) `fe2188d75a7356bc31b8ff3f0cd89c6bfe3bd4ba094184fe3605369a1ed64194`; [10M 17991733327](https://github.com/sergteje/Arquitectura/actions/runs/52148542161/artifacts/17991733327) `a7fcf566791abdbbff9834930375674061854bdc6e87464b59200a5352a9d1db`. Reconciliación raw 15725/8162/604 HTTP con cada summary.

**Durabilidad C# sin dependencia adicional:** primer run matriz utilizó analizador temporal Python stdlib (no bytes privados conservados). Implementación final `tests/load/WeatherTimeSeries.cs` file-based compiló con SDK11.0.101 y preserva todas las métricas. Control sintético de equivalencia de 7 CSV/resumen, tags desconocidos omitidos y recuento roto rechazado; recodificación de sólo puntos reales sanitizados de los tres ZIPs reproduce las siete salidas numéricas y resumen sin nueva carga ni reconstruir cuerpos/URLs privados. Ejecución real acotada adicional [52151049930](https://github.com/sergteje/Arquitectura/actions/runs/52151049930), head `fca8877a5fc31c308b79fbcf83cb8969810d660f`, ambos jobs verdes, [artefacto 17992752275](https://github.com/sergteje/Arquitectura/actions/runs/52151049930/artifacts/17992752275) SHA256 `dc9725dd0de756b7a224eb8a336589a1cbdd4dc6e4b8bab5242cf4478b2a19c5`, CRC y manifiesto individual SHA de10 archivos verificados, hash fuente C# `374341c7ff7828927a55f078131e9f8439f93b1e51737a15bcd59efce2146773`. Mixed100k31,174s,916 HTTP/935 checks,29,38 RPS; 8.026 contadores reconciliados, XE0, fixture100k/4000 e idempotencia exacta. No repetimos los15min porque sólo cambió el analizador, no el workload. Trigger temporal retirado; final es manual exclusivo.
