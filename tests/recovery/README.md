# Recuperación del laboratorio (#354)

Workflow **Recovery lab**, `workflow_dispatch` desde `master`, únicamente en este repositorio. CI desechable: DACPAC del commit, Compose development con SQL Server, Redis y API/Hangfire, credenciales nuevas enmascaradas y sólo loopback; destruye volúmenes del runner al terminar. No tocar producción ni base existente. El artefacto `restart.tsv` contiene únicamente el SHA, run/attempt, tiempos y resultados categóricos; no payloads, logs, bearer, contraseñas, archivos o backups.

## REC-01: reinicio de dependencias y host

[Run 52148132090](https://github.com/sergteje/Arquitectura/actions/runs/52148132090), SHA `bc4a8c59223a359b27fb97196547223e00a095e5`, intento 1, ambos jobs verdes. [Artefacto 17991224669](https://github.com/sergteje/Arquitectura/actions/runs/52148132090/artifacts/17991224669), 439 bytes, ZIP SHA256 `dab697d544f7a59b911f65b58d4a63881fba190ed48cf2b347092c1199620990`, hash/CRC y contenido verificados. El script integrado es el mismo que ejecutó esa prueba, sólo se retira el trigger temporal.

| Escenario real | Resultado observado |
|---|---|
| SQL parado, API viva, lectura fresh | HTTP 500 `DATABASE_ERROR` después de 15.685 s; no se atribuye a SQL command timeout -2 sin evidencia. |
| SQL arrancado hasta salud + fresh/scope | 6.251 s hasta salud, identidad/valor/rowversion y scope exactos. |
| Redis parado, SQL vivo | lectura normal alcanza SQL, escritura válida y versión nueva, scope sigue comprobado. |
| Redis arrancado hasta salud | 0.985 s; lectura fresh correcta, lectura normal devolvió versión/valor antiguos por invalidación best-effort durante caída; **no** se afirma consistencia fuerte. Hallazgo #360. |
| CAS con versión antigua | HTTP 409, valor/versión nuevos intactos. |
| Host API/Hangfire detenido sin gracia | health no accesible; recuperación hasta health 21.238 s, mismo bearer sin nueva sesión. |
| Replay submission tras reinicio | respuesta byte-idéntica, 2 eventos de historial (created/submitted), acceso directo tenant ajeno 404, SQL confirma exactamente una solicitud enviada, evento submitted y receipt same-key. |

Tiempos de una sola ejecución en el runner, no SLA de producción; el reloj de recuperación empieza al iniciar cada contenedor y termina en health, luego se validan invariantes de negocio. La cache best-effort actualmente permite stale hasta TTL; las lecturas fresh y el control CAS verificaron que no se perdieron escrituras, pero #360 evalúa/propone eliminar esa ventana para frescura obligatoria. Ningún fallo HTTP de conectividad se cuenta como éxito funcional. No se toca el entorno productivo.

## REC-03: backup, checksum y restauración en base separada

[Run 52148838776](https://github.com/sergteje/Arquitectura/actions/runs/52148838776), SHA `be98e41f0d35f5d0895c694733bcad5ef627527e`, intento 1, job backup 161255099242 verde. [Artefacto 17991971457](https://github.com/sergteje/Arquitectura/actions/runs/52148838776/artifacts/17991971457), 317 bytes, ZIP SHA256 `ef6fef499e9ddfa171ec42b17e8e2e8769f943afe66205f91485d5f52ae03306`, hash/CRC y `backup.tsv` verificados.

Seleccionar perfil manual `backup`. Copia SQL sintética, no datos de usuarios, sin sobrescribir la base origen. BACKUP DATABASE WITH CHECKSUM y RESTORE VERIFYONLY: 335 ms; motor procesó 1.042 páginas (0,111 s). Tras backup se confirmó una versión Weather nueva en **origen**. RESTORE DATABASE WITH MOVE/CHECKSUM a la DB nueva `ArquitecturaRecovery`, DBCC CHECKDB: 757 ms conjuntamente; motor restauró 1.042 páginas (0,095 s). Se comprueba que origen conserva valor/versión nuevos y restauración conserva valor/rowversion exactos del instante de backup, no se afirma RPO cero ni backup continuo. Organización/membership y solicitud/línea/evento/receipt exactos. El host real se recreó contra la base restaurada, health 4.197 s; mismo bearer, GET fresh exacta, replay byte-idéntico y tenant ajeno denegado.

La prueba de upgrade DACPAC baseline→candidate, `BlockOnPossibleDataLoss`, datos y Weather rowversion protegidos sigue en Integration, no se duplica ni se afirma upgrade sobre restauración. El backup/archivos permanecieron únicamente en el volumen efímero, destruido al terminar; no se subió .bak ni información sensible. RTO de estas muestras pequeñas no es SLA real.

## Alcance restante

- #356: kill host real **durante** trabajo durable, recuperación del lease, atomicidad y una sola notificación/archivo; import síncrono (no inventar worker), distinguir gaps de las pruebas existentes de fence/lease/rollback.
- #360: ventana stale reproducida, definición de política de frescura y corrección independiente.

No sustituye la CI ordinaria, las pruebas live de outbox/export/PDF/import, la integración de DACPAC ni la prueba de carga. No hay dependencia nueva ni datos reales.