# TC-01 — Piloto Testcontainers de SQL Server y Redis

## Objetivo y límites

Este piloto permite arrancar dos servicios desechables y ejecutar **cinco tests que ya existen** en `Arquitectura.Tests` desde una única entrada. No implementa otra suite, no toca módulos de producto, no cambia el grafo de paquetes de los tests existentes y no sustituye Integration, Auth lifecycle, Compose, Playwright, cobertura ni Stryker.

Un launcher C# de pruebas (`Arquitectura.TestcontainersPilot`, no empaquetable) posee los dos contenedores y la red durante una ejecución. Utiliza el `dotnet test` nativo de SDK 11.0.101 y xUnit v3/MTP v2 en un proceso hijo con configuración de prueba aislada. El launcher no llama métodos de tests desde otros tests ni modifica variables de configuración globales del proceso. No se crea un contenedor por Fact.

| Caso existente | Contrato ejercitado |
| --- | --- |
| `LiveServiceContractTests.Sql_GetTableDefinition_ReturnsSeededMetadataAndColumns` | Consulta SQL tipada del metadato DataTable sembrado |
| `LiveServiceContractTests.RedisCache_RoundTripsPayloadWithExpiryAndEvictsOnlyMatchingKeys` | Serialización/cache real, TTL y eliminación por prefijo aislada |
| `CacheGenerationLiveTests.LateReaderCannotRepopulateCurrentGeneration` | Carrera real de dos conexiones Redis y cambio de generación |
| `WeatherPersistenceLiveTests.WeatherCrudAndExtremeOffset_UseActualPersistence` | API real en TestServer, autenticación, modificación concurrente CAS, versión del grid y extremos de paginación |
| `LabRequestLiveTests.RealSqlAndHttpEnforceOrganizationPermissionsCompareAndSwapAndRollback` | API/SQL real, autorización por organización, integridad cruzada, versión binaria, CAS, rollback y precios exactos |

La selección es una lista fija de cinco FQNs. Se exige descubrimiento exacto de esos cinco y el informe xUnit XML con los cinco resultados Pass, sin omitidos. Se reutilizan las mismas clases de integración, configuración de DI, SQL procedures, cache y aserciones; el piloto no pretende añadir cobertura de mutación ni sustituir la batería completa SQL/Redis/AuthLive.

## Aislamiento

- Docker Engine local Linux (incluido WSL2 con socket Unix local), no Docker remoto. SQL Server Developer 2025 y Redis 8 Alpine con los **mismos digests observados** en la CI real de Arquitectura.
- Red bridge interna, exactamente dos endpoints IPv4 privados de esa subred, **cero puertos publicados** (ni wildcard, ni IPv6), sin gateway/ruta por defecto y DNS local. Se inspecciona el estado real de Docker antes de conectar y sólo se utiliza la dirección obtenida del contenedor y red verificados. El acceso desde el host usa esa red privada; no se expone el servicio en un puerto del host.
- Los builders MsSql y Redis del módulo por defecto solicitan un puerto publicado dinámico; en una red interna Docker no lo mapea. El piloto utiliza los contenedores y configuraciones públicas tipadas de ambos módulos con builders explícitos sin PortBindings. No usa reflexión ni evita el control de inicio de Testcontainers.
- SQL17/master y LOCK_TIMEOUT 15 segundos comprobados con SqlClient; Redis8 y PING con el cliente real no-admin antes de desplegar datos. Conexión SQL 5s, comando 15s para el consumidor, cifrado y confianza de certificado únicamente del laboratorio. El timeout/limite de instalación es independiente. No se cambia el timeout de los repositorios de producto.
- Nombres únicos, datos sintéticos, contraseñas SQL/Redis/JWT aleatorias en cada ejecución y configuración de hijo generada. No hereda cadenas de conexión, endpoints de producción, Seq/OTLP ni credenciales de aplicaciones. Directorio de documentos temporal, correo desactivado; no se monta el socket Docker dentro de los contenedores.
- El launcher elimina ambos contenedores y su red tras éxito, fallo o cancelación mediante `await using`. Se prueba una cancelación deliberada real después de readiness de ambos contenedores y antes de desplegar datos, exigiendo código130 y cero recursos. CI verifica la etiqueta exacta de ejecución y, si quedara algún recurso, falla y limpia sólo esa etiqueta, nunca usa un prune general.

## Dependencias exclusivamente de pruebas

`Testcontainers.MsSql` y `Testcontainers.Redis` 4.17.0 (MIT), mismos clientes de la aplicación `Microsoft.Data.SqlClient` 8.0.0 y `StackExchange.Redis` 3.6.0; `Microsoft.Bcl.Cryptography` 10.0.16 conserva el pin existente que evita la versión vulnerable 10.0.15. El analizador ResulTus 1.10.0 se hereda de Directory.Build.props, igual que los demás proyectos. La auditoría inicial documentó un lock nativo NuGet con **29 nodos** (5 directos incluido analizador, 23 transitivos y 1 central transitive); Docker.DotNet.Enhanced 4.3.3 y handlers/X509, SSH.NET 2026.0.0, BouncyCastle 2.7.0, SharpZipLib 1.4.2, RESPite 3.6.0 y System.IO.Hashing 10.0.16. Todos los nuevos paquetes de contenedores/licencias auditados, restauración bloqueada con advisories de todas las transitivas. El paquete SNI de SqlClient tiene licencia Microsoft dev/test; no se redistribuyen binarios.

Se utiliza SqlPackage 170.6.60 ya usado por las CI de Arquitectura. Archivo oficial, SHA256, SHA512, CRC y firma validados, runtime oficial .NET 10.0.16 verificado. `Microsoft.SqlServer.Dacpacs.Master` **160.2.1** se obtiene sólo como referencia de herramienta SQL160 para el DeployReport/Script/Publish estricto, sin dependencias, sin runtime y licencia propietaria Microsoft SQL Server System DACPAC que permite desarrollo/pruebas e interno; no se almacena el binario ni se sube a artefactos públicos. El usuario ha sido informado y autorizado este uso. Se verifica firma Microsoft/NuGet con timestamp, SHA256/SHA512/CRC y el binario exacto `c3db2d40a0d0e15220622c6de723ba8fe6213a23c8bcbcac884212733fc40ccd`, **idéntico al master.dacpac SQL160 instalado en SSDT 18.13.12503.80** (model SHA `6106cef26c2d25b3ed0789d34cd847406ce5701702e67f49262997647c399850`, 2513 identidades).

Se conserva el DACPAC construido por el SQL project existente (compatibilidad SQL160), hash exacto del artefacto y el seed `Arquitectura.Database/dbo/Seed/DataTable_Metadata_Seed.sql` original. La referencia de sistema verificada sólo acompaña una copia del DACPAC en directorio temporal con el mismo hash; no modifica el esquema ni el SQL project. Se exige DeployReport fresh exclusivamente Create, sin alertas y flags seguros `BlockOnPossibleDataLoss=true`, `AllowTableRecreation=false`, `DropObjectsNotInSource=false`, `AllowIncompatiblePlatform=false`, `VerifyDeployment=true`. No se reconstruye ni publica master, ni se elude el modelo.

## Ejecución reproducible

Workflow independiente: manual o cambios del piloto/configuración de herramientas/dependencias. La CI conserva intactos los flujos obligatorios. Se construye el mismo proyecto SSDT en Windows, verifica el artefacto, restaura el launcher con lock, construye las pruebas existentes sin modificar sus locks y ejecuta el piloto en Ubuntu. El proyecto fuera de la solución CLI es deliberadamente opt-in; su compilación, lock/auditoría y prueba real están en este workflow.

Reproducción desde la raíz en Linux con SDK 11.0.101, Docker Engine local Unix, Python3 y un DACPAC real Release construido en SSDT Windows de la misma revisión. No usar ninguna base de datos real. El hash debe proceder del artefacto aceptado; cualquier cambio del seed/proyecto de tests exige revisar el piloto, no saltar su gate.

```bash
export RUNNER_TEMP="$(mktemp -d)"
export TC445_SOURCE_ROOT="$PWD"
export TC445_DACPAC="/ruta/absoluta/Arquitectura.Database.dacpac"
export TC445_DACPAC_SHA256="sha256-del-artefacto-verificado"
export TC445_TOOL_ROOT="$RUNNER_TEMP/tc445-verified-tool"
export TC445_EVIDENCE_ROOT="$RUNNER_TEMP/tc445-evidence"
export TC445_RUN_TOKEN="local-$(date +%s)-$$"
export TC445_RUN=1 TESTCONTAINERS_RYUK_DISABLED=true
mkdir "$TC445_EVIDENCE_ROOT"
bash tests/TestcontainersPilot/prepare-sqlpackage.sh
dotnet restore tests/TestcontainersPilot/Arquitectura.TestcontainersPilot.csproj --locked-mode --configfile .github/nuget-audit.config
dotnet build tests/TestcontainersPilot/Arquitectura.TestcontainersPilot.csproj -c Release --no-restore
dotnet build Arquitectura.Tests/Arquitectura.Tests.csproj -c Release -p:CI=true
dotnet run --project tests/TestcontainersPilot/Arquitectura.TestcontainersPilot.csproj -c Release --no-build --no-restore -- --run
```

El launcher requiere preparación nueva del directorio de herramientas para cada ejecución normal y crea por sí mismo la red, contenedores, base desechable y configuración del hijo. Para comprobar cancelación antes de datos, usar la misma entrada con `--cancel-after-preflight`, guardando evidencia en otro directorio y esperando código 130. Si se termina forzadamente el proceso local, inspeccionar y limpiar sólo recursos con etiqueta `arquitectura.tc445=$TC445_RUN_TOKEN`. Los ficheros de herramienta son temporales y no se distribuyen; conservar sólo evidencia sanitizada.

## Evidencia inicial y lecciones

- V1: se verificó inicio real, red/endpoint/puertos y cleanup tras fallo técnico; INFO con StackExchange.Redis exige admin, por lo que conservamos cliente no-admin y versión comprobada dentro del contenedor.
- V2: preflight tipado SQL17/Redis8 correcto. El DeployReport estricto detectó la referencia externa master.dacpac SQL160 ausente; no se deshabilitó la verificación. Se auditó la referencia oficial 160.2.1 hasta encontrar coincidencia **binaria** con SSDT (las posteriores difieren); referencia sólo temporal.
- V3: [52350196449](https://github.com/sergteje/Arquitectura/actions/runs/52350196449), commit `188db6b33e47530a8ef6324a938f5545f66c93d2`, dos jobs verdes, exactamente 5/5 XML Pass y 0 omitidos. DACPAC SHA `20cf1e4ae84d202ff997e38111d125e80be2a7daef4db2fd2b99b3931bfab9db`; informe fresh Create383, 0 alertas, seed exacto. Evidencia ZIP SHA `43508b040ef201dac0224af5147b9e41367d95c95cb26127def075afd8d19456`, CRC13, manifiesto12, sin secretos ni referencia binaria. Lock nativo [52346641959](https://github.com/sergteje/Arquitectura/actions/runs/52346641959), artefacto SHA `171d29312cae7fedd36a55bc47c21b24d9cb3d06d24ba5e75d1d9c6163562b6c`, 29 nodos sin avisos en esa consulta.

Mediciones de esa prueba (no son tiempos SLA ni comparación con toda la batería): readiness y preflight de ambos 11.322 s, DACPAC y seed 38.864 s, ejecución de los cinco tests existentes 20.932 s (incluye lanzamiento y descubrimiento), total 71.426 s con cleanup; cancelación real y cleanup 8.055 s. El beneficio observado es reproducir esas pruebas con una sola entrada y sin contenedores preexistentes/puertos fijos/credenciales manuales. Una ejecución correcta y una cancelación verificada no prueban una reducción estadística de tiempos ni estabilidad de todo el pipeline. Mantener la CI completa obligatoria.

### Revalidación tras ampliar el modelo SQL de #449

La prueba [52398095556](https://github.com/sergteje/Arquitectura/actions/runs/52398095556), commit `75e2d44361027cd3ece23ca1f48afecf6166b251` sobre `6ab7ee1c9dac1189d4a2e5132a18298e178da527`, repitió los mismos nueve blobs y los jobs exactos con el DACPAC actualizado. Dos jobs verdes, DACPAC SHA `c5a60334dfcba6fc6279f7bc30884c764491b8bfad7e0825afe2d152130a7c93`, informe Create383/0 alertas, XML 5/5 Pass sin omisiones, mismo seed/lock nativo29 sin advisories y tres locks existentes intactos. Evidencia ZIP `18092442639` SHA256 `1b355525a4919dd4aca59239b5b95808a0a93a1215a523174a6de139cb005894`, CRC13/13, 12 hashes del manifiesto comprobados, sin referencia binaria ni credenciales. Startup10,339s; publicación+seed29,869s; cinco tests14,420s; total54,854s con cleanup cero; cancelación real y cleanup4,822s, sin recursos etiquetados. Resultado histórico, no comparación estadística ni afirmación de ejecución en una revisión posterior. Trigger temporal retirado forward en `e5288b25ea240255e859c2fd910e3a714d2b87f9`.
