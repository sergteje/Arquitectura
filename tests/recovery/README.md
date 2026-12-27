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

## Alcance restante

- #356: kill host real **durante** trabajo durable, recuperación del lease, atomicidad y una sola notificación/archivo; import síncrono (no inventar worker), distinguir gaps de las pruebas existentes de fence/lease/rollback.
- #357: BACKUP/RESTORE real en DB separada, checksum, contenido/scope/rowversion y API; no repetir la comprobación DACPAC upgrade de Integration (#313), que ya verifica update del esquema y datos.
- #360: ventana stale reproducida, definición de política de frescura y corrección independiente.

No sustituye la CI ordinaria, las pruebas live de outbox/export/PDF/import, la integración de DACPAC ni la prueba de carga. No hay dependencia nueva ni datos reales.