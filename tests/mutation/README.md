# Mutación manual y progresiva — #251 / #310

## Guía de consulta vigente (30/12/2026)

- [Selector manual vigente](../../.github/workflows/mutation-pilot.yml): 96 ámbitos configurados, cerrados y en idéntico orden al runner y al verificador. El workflow permanece manual desde master; no hay ejecución periódica.
- [Baselines](baselines.json): 103 snapshots históricos aceptados, incluidos los de revalidación; cada par (scope, proofCommit) conserva su evidencia.
- [Ledger por ruta](ledger.md) y [revisión residual](residual-review.md): 273/315 rutas contabilizadas (174 medidas,98 con cero mutantes generados,1 sólo inválidos y42 pendientes de evidencia de mutación). La evidencia parcial de Weather scheduler conserva sus límites; #310 sigue abierto. No equivale a cobertura total ni a puntuación global.
- Las secciones de evidencia de este documento conservan sus resultados, fechas, hashes y limitaciones originales; no se suman puntuaciones históricas ni se atribuyen a una ejecución nueva.

## Contexto inicial e histórico

La enumeración del selector incluida a continuación corresponde a las primeras olas y se conserva como referencia histórica, no como catálogo vigente. Para elegir un ámbito, consultar siempre el selector enlazado arriba.

Objetivo: medir si las pruebas existentes de cada shard detectan errores introducidos por Stryker, con contabilización progresiva en [ledger.md](ledger.md). No sustituye a los gates normales ni añade dependencias a la aplicación. Sólo GitHub Actions, runner efímero Ubuntu 24.04, sin entorno de producción, SQL ni datos reales. SDK11.0.101 y xUnit v3/MTP sin modificar runner. Workflow manual desde master, selector cerrado `numerics` (por defecto, piloto ya verificado), `http-results` (MUT-01a), `organizations-access` (MUT-01b), `auth-credentials` (MUT-02a), `auth-sessions` (MUT-02b), `auth-recovery-validation` (MUT-02c), `lab-pricing-custom-fields` (MUT-03a), `auth-domain-contracts` (MUT-02d), `lab-request-workflow` (MUT-03b), `auth-declarations` (MUT-02e), `lab-request-service-validation` (MUT-03c), `lab-request-trace` (MUT-03d), `weather-core` (MUT-03e), `organizations-invitations` (MUT-04a), `organizations-settings-series` (MUT-04b), `organizations-job-panel` (MUT-04c Organizations), `datatable-query-rules` (MUT-04a DataTable, #333), `datatable-definitions-execution` (MUT-04b DataTable, #334), `datatable-preferences-views` (MUT-04c DataTable, #335), `datatable-export-contract` (MUT-04d DataTable, #336), `datatable-validators` (MUT-04e-A DataTable, #337), `datatable-scoped-query-service` (MUT-04e-B DataTable, #337), `query-caching` (MUT-05a, #431), `documents-service` (MUT-05b, #432), `pdf-report-jobs` (MUT-05c, #433), `sql-error-classification` (MUT-07a, #439), `abstractions-domain` (MUT-05e, #440), `organization-inbox` (MUT-05d, #438) o `host-security-boundaries` (MUT-06, #475). No aceptar globs, rutas ni filtros arbitrarios: cada opción tiene JSON fijo, proyecto único, clases y rutas allowlisted. El runner rechaza cualquier otro valor antes de acceso a red.

[baselines.json](baselines.json) (`schemaVersion: 1`) conserva sólo snapshots aceptados por shard: SHA exactos de fuente y tests, run/job/artefacto y digest verificados, conteos y selección real. Cada snapshot histórico se identifica por el par (scope, proofCommit), sin sustituir el anterior al revalidar el mismo shard. Añadir un nuevo registro sólo tras la aceptación; comprobar SHA256 y CRC del ZIP, baseline XML con todos los casos `Pass`, selección real y conteos por fichero. Conservar el histórico sin mezclar scores ni atribuirlo a un master no ejecutado. No copiar JSON crudo de Stryker, HTML, logs, snippets de mutaciones ni credenciales. Si caduca el artefacto, el registro agregado permanece y su checksum identifica la prueba histórica. El `scoreDefinition` global es el valor por defecto de los snapshots existentes; sólo #440 lleva una definición propia compatible con schemaVersion 1 que incluye su RuntimeError documentado como no detectado. No se recalculan scores históricos.

- `numerics`: `BuildingBlocks.Abstractions`, `Currency.cs`, `Money.cs`, `Quantity.cs`, `ScaledInteger.cs`, clase `Arquitectura.Tests.Numerics.ScaledNumberTests`. Sin cambio del JSON de piloto ni de su ejecución de tests/score.
- `http-results`: `BuildingBlocks.AspNetCore`, exactamente `ResultStatus.cs`, `ResultHttpResults.cs`, `RequestResultHttpResults.cs`, clases `Arquitectura.Tests.Host.ResultHttpResultsTests` y `Arquitectura.Tests.Host.RequestResultHttpResultsTests`. Sólo DefaultHttpContext/stream en memoria, sin servicios externos; se ejecuta una baseline MTP por clase, XML separado. Filtro Stryker MTP `ClassName=<FQN>|ClassName=<FQN>` con igualdad exacta y OR, soportado por el [parser del commit fijado](https://github.com/stryker-mutator/stryker-net/blob/66294b6cc0c2e924fa03e974d62c09b9ed82c6da/src/Stryker.TestRunner.MicrosoftTestPlatform/TestCaseFilterExpression.cs).

- `organizations-access`: `Modules.Organizations`, exactamente `Features/OrganizationAccess.cs`, `Features/OrganizationRbac.cs`, `Features/OrganizationRbacHandlers.cs`, `Features/WorkContext.cs`; clases `Arquitectura.Tests.Modules.OrganizationAccessTests`, `Arquitectura.Tests.Modules.OrganizationRbacTests`, `Arquitectura.Tests.Modules.WorkContextTests`. Repositorio y actor dobles estrictos (sin SQL/servicios), baseline por clase y mismo filtro FQN exacto OR. La referencia directa del proyecto de test al core ya existente transitivamente permite al resolver de Stryker 5.2 seleccionar ese proyecto; no hay referencia nueva de aplicativo/runtime.

- `auth-credentials`: `Modules.Auth`, exactamente `Features/Auth/PasswordHasher.cs`, `Services/RefreshTokenHash.cs`, `Services/AccountRecovery.cs`; clases `Arquitectura.Tests.Modules.PasswordHasherTests`, `LoginCommandHandlerTests`, `ChangePasswordCommandHandlerTests`, `AccountRecoveryHandlerTests` (mismo namespace). Criptografía .NET local y dobles de repositorio/requests/JWT, ningún servicio. Referencia test-only directa al core ya transitivo para resolver el target; sin nuevas dependencias de aplicación. Filtro MTP ClassName OR exacto, XML por clase.

- `auth-sessions`: `Modules.Auth`, exactamente `Features/Auth/Handlers/AuthHandlers.cs` y `Features/Auth/Handlers/OwnSessionHandlers.cs`; clases `Arquitectura.Tests.Modules.LoginCommandHandlerTests`, `ChangePasswordCommandHandlerTests`, `OwnSessionHandlerTests`, `RegisterLogoutCommandHandlerTests` y `AuthClockTests` (mismo namespace), `Arquitectura.Tests.Host.PasswordChangeBoundaryTests` y `OwnSessionEndpointTests`. Dobles de repositorio/JWT, TestServer en memoria Development, conexión SQL vacía y claves efímeras; sin servicios. Reutiliza referencia Auth directa test-only de MUT-02a, filtro MTP ClassName OR exacto, XML por clase.

- `auth-recovery-validation`: `Modules.Auth`, exactamente `Features/Auth/Handlers/AccountRecoveryHandlers.cs` y `Features/Auth/Validators/{AuthValidators,AccountRecoveryValidators,OwnSessionValidators}.cs`; clases `Arquitectura.Tests.Modules.AccountRecoveryHandlerTests`, `AuthContractValidatorTests`, `Arquitectura.Tests.Mediator.ContractValidationGoldenTests`, `Arquitectura.Tests.Host.AccountRecoveryEndpointTests`, `PasswordChangeBoundaryTests`, `OwnSessionEndpointTests`, `IdentityCompositionTests`. Dobles, validadores directos, TestServer Development (conexión SQL vacía/key efímera, recovery worker deshabilitado y requests/repo mock), composición local con Redis/cache/mail/actor mock y startup negativo sintético que comprueba no secretos montados y aborta antes de servicios. Reutiliza referencia Auth directa test-only; filtro MTP ClassName OR exacto, XML por clase, sólo loopback/env aislado.
- `lab-pricing-custom-fields`: `Modules.LabRequests` core, exactamente `Features/LabRequestPricingRules.cs` y `Features/LabCustomFieldRules.cs`; clases `Arquitectura.Tests.Numerics.LabRequestPricingTests`, `Arquitectura.Tests.Modules.LabCustomFieldRulesTests`, `Arquitectura.Tests.Persistence.LabRequestRepositoryContractTests`, `Arquitectura.Tests.Persistence.LabCustomFieldRepositoryTests`. Sólo lógica pura y fixtures `LabRequestSqlFixture` (Moq DbConnection, lector DataTable, colección SqlCommand; ninguna conexión SQL real), tests directos y proyección del core. Referencia test-only directa al core ya transitivo para resolver target; no nueva dependencia de aplicación. Filtro MTP ClassName OR exacto, XML por clase; fixture/helpers incluidos en provenance.

- `auth-domain-contracts`: `Modules.Auth`, exactamente `Contracts/{AccountRecoveryContracts,SessionManagementContracts}.cs`, `Domain/User.cs`, `Errors/AuthErrors.cs`. Clases `Arquitectura.Tests.Modules.{LoginCommandHandlerTests,RegisterLogoutCommandHandlerTests,ChangePasswordCommandHandlerTests,OwnSessionHandlerTests,AccountRecoveryHandlerTests}` y `Arquitectura.Tests.Host.{AccountRecoveryEndpointTests,OwnSessionEndpointTests,PasswordChangeBoundaryTests}`. Dominio local, mocks estrictos y TestServer Development in-memory con SQL vacío, recovery disabled y claves efímeras; sin servicios externos. MTP ClassName OR exacto, XML por clase; distinguir archivos con cero generado de mutados, no score para los primeros.
- `lab-request-workflow`: `Modules.LabRequests` core, exactamente `Features/LabRequestSubmission.cs` (SubmissionRules/Validator/Handler) y `Features/LabRequestTransition.cs` (TransitionRules/Validator/Handler/Workflow state). Clases `Arquitectura.Tests.Modules.LabRequestSubmissionTests`, `Arquitectura.Tests.Modules.LabRequestTransitionTests` y `Arquitectura.Tests.Modules.LabRequestWorkflowActivityTests`, 39 casos exactos (11/16/12); strict mocks ICurrentUser/repositorio, sin servicios externos, workflow en memoria, errores/cancelación y autoridad de receipt SQL correctamente separadas. Reutiliza referencia core test-only de MUT-03a, FQN MTP OR exacto.

- `auth-declarations`: `Modules.Auth`, exactamente `Contracts/{AuthCommands,AuthDtos}.cs`, `Persistence/IUserRepository.cs`, `Services/IJwtTokenService.cs`, `Properties/AssemblyInfo.cs`. Clases `Arquitectura.Tests.Modules.{LoginCommandHandlerTests,RegisterLogoutCommandHandlerTests,OwnSessionHandlerTests,AuthClockTests}`, `Arquitectura.Tests.Host.{OwnSessionEndpointTests,PasswordChangeBoundaryTests}`. Puertos/DTO/contrato declarativo; mocks, TestServer Development in-memory SQL vacío y claves efímeras; filtro MTP ClassName OR exacto, XML por clase. El resultado válido puede tener denominador cero (score nulo), siempre con todas las rutas exactas presentes en reporte; sin afirmar mutación de implementación o redacción universal.

- `lab-request-service-validation`: `Modules.LabRequests` core, archivos exactos `Features/LabRequestValidators.cs`, `Features/LabRequestService.cs`, `Features/LabRequestHandlers.cs`, `Features/LabRequestAuditHandlers.cs`; FQN `Arquitectura.Tests.Modules.LabRequestTests`, `LabRequestHistoryTests`, `LabCustomFieldServiceTests`, `DocumentSeriesTests` (NumberFormat llama directo a LabRequestRules.IsDocumentNumber). Strict mocks in-process, sin SQL/red/servicios ni mutación del core Organizations; reutiliza la referencia test-only LabRequests.

- `lab-request-trace`: `Modules.LabRequests` core, archivo exacto `Features/LabRequestTrace.cs`, FQN `Arquitectura.Tests.Modules.LabRequestTraceTests`. Actor/repositorio strict mock, handlers y validadores directos; no SQL ni servicios externos, reutiliza la referencia test-only existente.
- `weather-core`: `Modules.Weather` core, rutas exactas `Features/Weather/Validators/WeatherForecastValidators.cs`, `Features/Weather/WeatherVersion.cs`, `Features/Weather/Handlers/WeatherForecastHandlers.cs` y `Features/Weather/Mapping/WeatherForecastMapper.cs`; cuatro clases exactas de validación, handlers, mapping y golden contract (12/15/5/1, 33 casos); FakeTimeProvider, mocks estrictos, no SQL/Redis live. El caso de mediador generado con host permanece en la batería ordinaria, fuera del selector puro.

- `organizations-invitations`: `Modules.Organizations` core, rutas exactas `Features/OrganizationInvitations.cs`, `Features/OrganizationInvitationHandlers.cs`, `Contracts/OrganizationInvitationContracts.cs`; FQN `Arquitectura.Tests.Modules.OrganizationInvitationTests`. Actores/repositorio con dobles estrictos, hash de propósito local y contratos de redacción; no SQL ni servicios externos. La referencia test-only existente permite resolver el core.
- `organizations-job-panel`: `Modules.Organizations` core, rutas exactas `Features/OrganizationJobPanel.cs`, `Errors/OrganizationJobErrors.cs`; FQN `Arquitectura.Tests.OrganizationJobs.OrganizationJobPanelTests`. Dobles estrictos de actor/permisos/repositorio, sin I/O SQL o Hangfire.
- `datatable-definitions-execution`: cinco rutas core exactas (`Contracts/DataTableOperators.cs`, `Providers/GridAggregatePlan.cs`, `Providers/GridDataProviderRegistry.cs`, `Features/DataTable/Handlers/DataTableDefinitionHandlers.cs`, `Features/DataTable/Handlers/DataTableGridDataHandlers.cs`); FQNs `Arquitectura.Tests.Modules.DataTableDefinitionTests`, `Arquitectura.Tests.Modules.GridAggregatePlanTests`, `Arquitectura.Tests.Modules.DataTableExposureTests`, `Arquitectura.Tests.Modules.DataTableBaselineProbesTests`, `Arquitectura.Tests.Modules.DataTableGridDataTests`, `Arquitectura.Tests.Modules.LabRequestScopedGridTests`. Dobles estrictos, consultas/definiciones sintéticas, sin SQL real.
- `datatable-export-contract`: `Modules.DataTable` core, cinco rutas exactas `Contracts/DataTableDtos.cs`, `Features/DataTable/Validators/DataTableExportShapeRules.cs`, `Persistence/ExportFilterPayload.cs`, `Features/DataTable/Handlers/DataTableHandlers.cs`, `Features/DataTable/Handlers/DataTableExportStatusHandlers.cs`; FQNs `Arquitectura.Tests.Modules.DataTableExportContractTests`, `LabRequestScopedExportContractTests`, `DataTableExportPayloadTests`, `GridAccessPolicyTests`, `DataTableExposureTests` (mismo namespace) y `Arquitectura.Tests.Mediator.ContractValidationGoldenTests`, más `Arquitectura.Tests.Modules.LabRequestScopedExportMalformedProjectionTests` tras #415/#418 y `Arquitectura.Tests.Modules.ExportExpiryClockTests` tras reloj determinista #443. XML por clase, 116 casos exactos (57+16+11+5+12+1+2+12), paridad con selección MTP; sólo JSON, mocks estrictos, FakeTimeProvider y MemoryStream, sin SQL, filesystem, host ni storage/cola reales. El Fact de mediador generado se conserva en `ExportExpiryClockGeneratedDispatchTests`, fuera del selector puro.
- `datatable-validators`: `Modules.DataTable` core, ruta única `Features/DataTable/Validators/DataTableValidators.cs`; FQNs `Arquitectura.Tests.Modules.DataTableDefinitionTests`, `DataTableDataProbeTests`, `DataTablePreferencesTests`, `DataTableViewsTests`, `DataTableExportContractTests`, `DataTableValidatorBoundaryTests` (mismo namespace) y `Arquitectura.Tests.Mediator.ContractValidationGoldenTests`. XML por clase; en orden de configuración 208 casos (9+48+33+50+57+1+10), validadores públicos, JSON y dobles, sin SQL/host/filesystem real.
- `datatable-scoped-query-service`: mismo core, sólo `Scoped/LabRequestGridQueryRules.cs` y `Scoped/LabRequestGridService.cs`; FQNs `Arquitectura.Tests.Modules.LabRequestScopedGridTests` y `Arquitectura.Tests.Modules.LabRequestScopedExportContractTests`. 55 casos exactos (39+16), XML por clase; actores/repositorio/proveedor/cola/storage estrictamente simulados y MemoryStream, no clase mixta de exportación, SQL, filesystem, host ni servicios reales.
- `datatable-preferences-views`: `Modules.DataTable` core, rutas exactas `Features/DataTable/Validators/DataTablePreferencesRules.cs`, `Features/DataTable/Validators/DataTableViewRules.cs`, `Features/DataTable/Handlers/DataTablePreferencesHandlers.cs`, `Features/DataTable/Handlers/DataTableViewsHandlers.cs`; FQNs `Arquitectura.Tests.Modules.DataTablePreferencesTests`, `Arquitectura.Tests.Modules.DataTableViewsTests`, `Arquitectura.Tests.Modules.LabRequestScopedGridTests`. Dobles de repositorio/registro/proveedor estrictos y ThrowingConnectionFactory sintético; ningún acceso SQL real. No nueva referencia ni dependencia.
- `datatable-query-rules`: `Modules.DataTable` core, rutas exactas `Features/DataTable/Validators/DataTableQueryRules.cs`, `Features/DataTable/Validators/DataTableGroupByRules.cs`, `Contracts/GroupByJsonConverter.cs`; FQNs `Arquitectura.Tests.Modules.DataTableGridDataTests`, `Arquitectura.Tests.Modules.DataTableDataProbeTests`, `Arquitectura.Tests.Modules.LabRequestScopedGridTests`. Pruebas directas y dobles sin SQL real.
- `organizations-settings-series`: `Modules.Organizations` core, rutas exactas `Features/OrganizationSettingsService.cs`, `Features/OrganizationSettingsHandlers.cs`, `Features/DocumentSeriesService.cs`; FQN `Arquitectura.Tests.Modules.OrganizationSettingsTests` y `Arquitectura.Tests.Modules.DocumentSeriesTests`. Dobles de actor/repositorio estrictos; no I/O SQL, no servicios externos.

- `host-security-boundaries`: proyecto `Arquitectura.Host`, exactamente `Identity/CurrentUser.cs`, `Configuration/ProductionDeploymentSettings.cs`, `Web/Middleware/{ApiKeyMiddleware,LogBodyRedactor,RequestResponseLoggingMiddleware}.cs` y `Web/Jobs/JobsApiAuthorizationFilter.cs`. FQNs de `Arquitectura.Tests.Host`: ApiKeyMiddlewareEdgeCaseTests32, ApiKeyMiddlewareTests4, CurrentUserTests4, ProductionDeploymentSettingsTests16, JobsApiAuthorizationFilterTests3 (sólo esta clase en JobsApiTests.cs mixto), LogBodyRedactorTests17, RequestResponseLoggingMiddlewareTests24. 100 XML únicos Pass y selección MTP exacta; contextos HTTP/claims, config y streams en memoria, parsers sin abrir conexiones, sin WAF/host/servicios ni producción.

El validador exige XML único completo de cada clase, casos únicos y todos Pass; la suma coincide con la selección real de Stryker en su log, no todos los tests descubiertos. Verifica además el proyecto y las rutas exactas de cada fichero en el JSON y que el HTML existe. Ficheros sin mutantes significativos se conservan explícitamente con cero, score nulo si denominador cero; no se exige score positivo para la nueva familia ni se baja el gate de participación existente de numerics.

## Versión y excepción temporal (aprobada para #251 y reutilización aislada #310; caduca 2027-01-27 UTC)

- [dotnet-stryker 5.2.0](https://www.nuget.org/packages/dotnet-stryker/5.2.0), [release oficial](https://github.com/stryker-mutator/stryker-net/releases/tag/dotnet-stryker%405.2.0), commit `66294b6cc0c2e924fa03e974d62c09b9ed82c6da`, Apache-2.0, runtime .NET10.0.16 separado del SDK11. Paquete firmado, SHA256 `a5085504e781020f9f9096321c4d79aed586714bef4df7879526df90f07846b2`, 77 paquetes internos, 11 proyectos internos y una referencia; ninguna referencia runtime nueva en el aplicativo. Reporter HTML oficial 3.9.0, grafo npm previo de 17 dependencias sólo auditado, sin nueva instalación.
- YamlDotNet 18.1.0, [CVE-2026-142212 / GHSA-r5w3-c3gf-w53h](https://github.com/advisories/GHSA-r5w3-c3gf-w53h). Configuración JSON fija del repositorio, nunca YAML o entrada no confiable.
- LibGit2Sharp.NativeBinaries 2.0.324 incorpora libgit2 1.8.6 [commit oficial](https://github.com/libgit2/libgit2/commit/5853918c4c6a7b12f8becf4bd11ff4362ebb9020), binario Linux x64 SHA256 `b7d3970367f22564902ec958d0bd4276627113a86cbae2a01c62baecfeff5cea`. Inspección estática: enlaza libc/libpthread/libdl, incluye backend libssh2 y capacidades hash; no se presume deshabilitado SHA256. Riesgos conocidos: [CVE-2026-154428](https://github.com/advisories/GHSA-pxj2-q3ff-433q), [CVE-2026-154462](https://github.com/advisories/GHSA-8fjx-67wr-hmf8), [CVE-2026-5917](https://github.com/libgit2/libgit2/security/advisories/GHSA-xqj4-2j5v-rr75) y los avisos concretos de la [release upstream v1.8.8](https://github.com/libgit2/libgit2/releases/tag/v1.8.8) sobre checkout/merge/patch/repositorio/pack/HTTP (inventario de versión, no se afirma que cada camino sea alcanzable en este piloto):
  - GHSA-9346-3g96-rxw8, GHSA-7jgv-6j49-7xhr, GHSA-mg45-xxh9-48x3, GHSA-v33w-7x44-624p, GHSA-9v9r-jc77-4qjm, GHSA-7pgc-27cg-m868, GHSA-45q8-xj86-49x5, GHSA-3cr3-9gx4-948m, GHSA-cfj8-gwwr-ghw4, GHSA-fhx3-hc36-hr6m, GHSA-vvqg-227f-7j3w, GHSA-983m-x2hp-5mfj, GHSA-j8hq-x7pm-v8fm, GHSA-2g7x-qmw2-g6cg, GHSA-crh9-r6x9-3h4c, GHSA-7h23-68g7-c2v6, GHSA-6vm9-x3m6-rcc4, GHSA-gm46-mpxf-7mwp, GHSA-w8x5-64wh-978m, GHSA-wx5v-vg48-m2x3, GHSA-5qqv-mgjh-3qc7, GHSA-938v-4265-7754, GHSA-cf8m-p6xf-7c8v, GHSA-cwpg-43gc-2778.
  - La consulta OSV del commit nativo actual sólo devuelve CVE-2026-5917; no equivale a declarar inocuo el resto. Cualquier nuevo match exige revisión. Los demás avisos corregidos en [v1.8.6](https://github.com/libgit2/libgit2/releases/tag/v1.8.6) se consideran parcheados por upstream en ese commit.

**Control de riesgo, no parche:** se instala sólo el paquete firmado/digest verificado en feed temporal; ninguna herramienta se distribuye. Se auditan los 77 componentes managed y el grafo HTML (94 consultas OSV) y commit nativo, exactamente los avisos permitidos; cualquier diferencia bloquea. Si hay una release estable posterior o vence la fecha, se detiene y revisa, no se actualiza automáticamente. El checkout no conserva credenciales; el código fuente se copia con `git archive` a una ruta temporal sin repositorio Git, symlinks, submodules ni commit-graph. Since y baseline explícitamente desactivados, no dashboards ni remotos. El tool y los tests se ejecutan sin variables de credenciales, sólo loopback habilitado en namespace de red y usuario sin privilegios. Antes del namespace se restaura y compila el proyecto original con auditoría NuGet completa y advertencias de seguridad fatales; no se relajan los gates de aplicación. Se verifican los hashes de todos los archivos archivados después.

El informe distingue Killed, Survived, Timeout, NoCoverage, CompileError e Ignored, con ejemplos y desglose de cada archivo. No umbral de score nuevo: se exige evidencia de ejecución y selección real, no un porcentaje objetivo. Los JSON/HTML y log sin credenciales se retienen 7 días como artefacto de CI. Nunca publicar binarios de la herramienta.

## Evidencia numerics (piloto original inalterado)

Prueba real: [run 52100781879](https://github.com/sergteje/Arquitectura/actions/runs/52100781879), commit `dbb2b066002a6aeefb00bf870bc7a94535967421` sobre master `b05d868ca86a1489af670ea4f94287a2f6f11b4a`, job 161100962893 verde. Artefacto [17973025467](https://github.com/sergteje/Arquitectura/actions/runs/52100781879/artifacts/17973025467), 683.287 bytes, SHA256 `84521efa2f38095a86e6bff9fa13198ddf3574bca61aea81d2516e170c8413bb`, descargado y comprobado CRC, XML, JSON, HTML y procedencia. SDK11.0.101 y banner Stryker 5.2.0; baseline 48/48 tests de la clase existente; MTP seleccionó realmente 48 de 1429 casos descubiertos. Verificación final automática de los hashes del archivo fuente, informe y filtro pasó.

| Archivo | Killed | Survived | Timeout | NoCoverage | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| Currency | 10 | 0 | 0 | 0 | 0 | 0 |
| Money | 6 | 0 | 0 | 0 | 0 | 0 |
| Quantity | 1 | 0 | 0 | 0 | 0 | 0 |
| ScaledInteger | 14 | 2 | 0 | 0 | 5 | 1 |
| Total | 31 | 2 | 0 | 0 | 5 | 1 |

33 mutantes válidos analizados: **93,94%** (31/33, no se contabilizan 5 mutantes que no compilan ni 1 ignorado). Stryker 38,5s, compilación separada 24,7s. Mutante #126 de Quantity sustituye suma por resta y las aserciones lo detectaron; #120 fuerza aceptar moneda no válida y se detectó. Los dos supervivientes #132 y #134 modifican la guarda de longitud en `ScaledInteger.Parse` (AND → OR y >0 → >=0): el `long.TryParse` posterior rechaza vacío/desbordamiento y la comparación ordinal con el formato canónico exige una representación Int64 de 1–20 caracteres. Son equivalentes para el resultado observable, no una prueba ausente identificada. La guarda previa conserva el rechazo acotado al tamaño y se mantiene; no se añaden tests artificiales para subir el score.

Prueba repetida anterior [52100291120](https://github.com/sergteje/Arquitectura/actions/runs/52100291120): mismos resultados reales de Stryker, el paso posterior de validación C# falló por configuración local de restauración, corregido con convención `PublishAot=false`; el run final verde valida todo. No hubo cambio de producción, pruebas ni gates. El disparador push sólo existió en la rama de prueba; se retiró y la versión entregable es exclusivamente manual desde master. No se repite por cada PR. Revisar la excepción antes de ejecutar después de la fecha o si hay nueva release.


## Evidencia MUT-01a — contrato HTTP/RFC 9457 (#311)

Primer run real [52109521852](https://github.com/sergteje/Arquitectura/actions/runs/52109521852) SHA `78d1d160716dbbefcaea4528904db633e375244a`, ZIP [17975074944](https://github.com/sergteje/Arquitectura/actions/runs/52109521852/artifacts/17975074944) SHA256 `1cfcda9ef3fa02912283edd556e0cff69194297d753f9caa57e83632ddd2fd50` (hash/CRC verificados). Baselines MTP 18+9=27 casos Pass, pero Stryker seleccionó 19/1429: los 9 casos `TheoryData<Error,int>` no serializables se descubrieron como un solo nodo diferido. El validador rechazó el run, sin equiparar el score del informe a una aceptación completa. JSON conservado (7 killed, 2 survived, 3 compile-invalid, 1 ignored). Los 2 mutantes supervivientes observados eran:
- #6: literal `VALIDATION_ERROR` → `""`, el test de Error.Failure pasaba por fallback 400; faltaba comprobar precedencia del código legacy frente a una categoría contradictoria. Se añade verificación con Error.Unexpected en las mismas 5 filas legacy.
- #1: eliminación de `ArgumentNullException.ThrowIfNull(requestError)`; se prueba el contrato del argumento null, uso incorrecto excepcional del programador, no un fallo esperado del flujo Result/ROP.
- Serialización: se mantienen las mismas nueve categorías/estados y factories, ahora enum/int InlineData para descubrir cada caso MTP por separado. Sin cambio en producción ni filtro/validador relajado.

Revalidación real [52110005895](https://github.com/sergteje/Arquitectura/actions/runs/52110005895), SHA `221dca1d92cfe44cdc8284b8bf8eb6fec4ea47c7`, job161130563156 verde. ZIP [17976577197](https://github.com/sergteje/Arquitectura/actions/runs/52110005895/artifacts/17976577197) SHA256 `4294f2be72e37d0d27e725581e194fc2e0c25a47d193196d8092208741e2d028`, 669.061 bytes, hash/CRC/XML/JSON/HTML comprobados. SDK11/MTP baseline 18+10=28/28, selección Stryker exacta 28/1438 casos (validador verde). Aislamiento, pin y auditorías del piloto original intactos; 19,64s build separado y 31,29s mutación.

| Archivo | Killed | Survived | Timeout | NoCoverage | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| ResultStatus | 8 | 0 | 0 | 0 | 0 | 0 |
| ResultHttpResults | 0 | 0 | 0 | 0 | 0 | 0 |
| RequestResultHttpResults | 1 | 0 | 0 | 0 | 3 | 1 |
| Total | 9 | 0 | 0 | 0 | 3 | 1 |

**9/9 mutantes válidos generados detectados (100% de esta muestra, no del contrato HTTP general).** Los mutantes #1 y #6 previos se matan ahora; los 3 inválidos corresponden al patrón de variable `validationErrors` no compilable al forzar ramas/negar patrón, y uno fue ignorado por el filtro de bloque ya cubierto. `ResultHttpResults.cs` sólo reenvía a las extensiones del paquete con selector `ResultStatus.Map`; Stryker Standard lo incluyó en el informe pero no generó mutantes. Se registra explícitamente como revisado/sin mutantes generados, no como archivo mutado ni score ficticio. La lógica del paquete externo ResulTus no pertenece al denominador de Arquitectura. Los tests-only de contratos se integran aparte; el workflow definitivo no contiene trigger temporal push.


Final aceptación de los contratos de éxito explícitos: los wrappers single-error 201 (body y Location) y 202 (body) no tenían prueba de éxito en el shard original, aunque no generaron mutantes. Se añaden dos facts in-memory sin cambiar 204 ni producción. [Revalidación final 52110423321](https://github.com/sergteje/Arquitectura/actions/runs/52110423321), SHA `634545c11fc548cc75afeebe0dc9140721bb55bb`, job161131908414 verde, ZIP [17976970694](https://github.com/sergteje/Arquitectura/actions/runs/52110423321/artifacts/17976970694) SHA256 `35ef76b0acb52d2b0f4b78b6ed4bf0fcc54d9258e7ea0abab5873789ce6f4cd0`, 669.913 bytes (hash/CRC/XML/JSON/HTML comprobados). Baseline 20+10=30/30, selección Stryker 30/1440 exacta; 201, 202 y ambos 204 Pass en XML. Mismo desglose 9 killed/0 survived/0 timeout/0 no coverage/3 compile-invalid/1 ignored, score 9/9; 32,82s build, 42,22s mutación. Los dos mutantes observados anteriormente permanecen detectados. Este es el proof final de los blobs de test y tooling; se conserva V1 inválido/V2 válido para distinguir la corrección del descubrimiento y del contrato, sin repetir mutation al integrar si esos inputs no cambian.


## Evidencia MUT-01b — autorización multiempresa, RBAC y WorkContext (#312)

V1 [52115988820](https://github.com/sergteje/Arquitectura/actions/runs/52115988820), head `d887039778f6d9f7dc32bacab427386774f83f15`, ZIP [17978932027](https://github.com/sergteje/Arquitectura/actions/runs/52115988820/artifacts/17978932027) SHA256 `0f8343c6f508164648f152c67a44ca3481ab2addeea5fe0374f9937195d9549d` (hash/CRC verificados). Tres baseline MTP 10+30+8=48 Pass; resolver Stryker 5.2 no halló target mutable directo (0 posibles proyectos; sin reporte de mutación). Tests ya usan core Organizations por referencia transitiva desde Api/Infrastructure. Se añade sólo referencia directa **en Arquitectura.Tests al proyecto core existente**, no paquete ni referencia de runtime/app nueva. No se asigna score a V1.

V2 [52116351892](https://github.com/sergteje/Arquitectura/actions/runs/52116351892), head `8bfb9c125167958d8c8b31a735a6e47e1552829c`, job161150739969 verde, ZIP [17978727398](https://github.com/sergteje/Arquitectura/actions/runs/52116351892/artifacts/17978727398) SHA256 `14e1bdda002aaa96de654da6a0777a2874805923354567e7c9b1ca36eb6e31ec`, hash/CRC/XML/JSON/HTML verificados. SDK11/MTP baseline48/48, selección 48/1440 exacta; 61 killed,25 survived,1 no coverage,59 compile-invalid,0 timeout/ignored, **61/87=70,11%**. Build27,09s y mutación61,21s. Acceso 5 killed/5 inválidos; RBAC22 killed/1 survived/39 inválidos; handlers0 generados; WorkContext34 killed/24 survived/1 no coverage/15 inválidos.

Se identifican y prueban contratos reales sin modificar producción:
- RBAC empresa cero y WorkContext actor autenticado ID0: Result de autorización/scope y repositorio estricto no invocado.
- IDs positivos/canónicos con payload válido, límite Int64 exacto, nombre trimmed 1–100 y padre obligatorio, no aceptar un contexto sólo por otro campo presente.
- Calendario fiscal un día válido, fechas requeridas/ordenadas, año/periodo, reopen y revoke válidos con IDs/acción exactos, actor objetivo positivo.
- Asignación requiere todos los cinco IDs dependientes, fecha y versión hex16 (8 bytes), rechaza versión malformada sin excepción; prueba cada campo ausente y comando incompleto no llega a persistencia. El resultado válido conserva acción, IDs, fecha y versión exactos.
- Tres facts nuevos de WorkContext y aserciones reforzadas en tests existentes de WorkContext/RBAC, sin alterar Results/ROP, permiso/implementación de SQL ni filtros.

**V3 final** [52116963813](https://github.com/sergteje/Arquitectura/actions/runs/52116963813), head `bcd43e6818614d0ac16529ccc05cfefcf48a7228`, job161152715240 verde, ZIP [17979226767](https://github.com/sergteje/Arquitectura/actions/runs/52116963813/artifacts/17979226767) SHA256 `f1b17f25d6e48998144a6ae130735ccab54fcc89a171d76a9ff8b21a332a55d0`, 707.106 bytes, hash/CRC/XML/JSON/HTML verificados. Raw run exacto branch/head observado. Baseline 10+30+11=51/51, Stryker selección 51/1443; build21,33s, mutation41,89s. Mismo algoritmo/verificador, pin/auditoría/aislamiento; no se reejecutan numerics/HTTP porque añadir un caso/config fijo no modifica su algoritmo/inputs.

| Archivo | Killed | Survived | Timeout | NoCoverage | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| OrganizationAccess | 5 | 0 | 0 | 0 | 5 | 0 |
| OrganizationRbac | 23 | 0 | 0 | 0 | 39 | 0 |
| OrganizationRbacHandlers | 0 | 0 | 0 | 0 | 0 | 0 |
| WorkContext | 57 | 1 | 0 | 1 | 15 | 0 |
| Total | 85 | 1 | 0 | 1 | 59 | 0 |

**85/87 = 97,70% de los mutantes válidos generados de este shard** (24 supervivientes reales de V2 ahora detectados). No declarar 100%: sobreviviente #251 cambia comprobación de fechas HasValue AND por OR; por semántica lifted de DateOnly? <= devuelve false si falta cualquiera, por lo que resultado observable sigue inválido; tests reales de falta de fecha e igualdad conservados. #290 NoCoverage cambia literal de fallback de Action null; el switch anterior ya establece valid=false para null y Ensure descarta el valor intermedio, por lo que no se añade prueba artificial para activar un literal no observable. Ambos se mantienen en el denominador tal como Stryker los reportó. Los 59 compile-invalid quedan fuera; no restar supervivientes para inflar score. `OrganizationRbacHandlers.cs` sólo reenvía a core/ToRequestResult, reporte incluye cero mutantes generados y tests handler conservan identidad, BIGINT y decisión de repositorio: revisado sin score. Este shard no muta SQL ni autorización efectiva SQL real, que sigue cubierta por integración separada y contabilización futura #310. Tests/ref y tooling/ledger se integran en PRs seriales separadas, temporal trigger retirado.

## Evidencia MUT-02a — material de credenciales Auth (#315)

Primer run [52116097768](https://github.com/sergteje/Arquitectura/actions/runs/52116097768), SHA `0df68ae647a0b1a422da83040253f2a1043fb442`: baseline aislada 7+4+5+4=20 Pass y auditorías correctas, pero Stryker no pudo resolver el proyecto core Auth ("Scanning 0 possible targets"); estaba sólo transitivamente referenciado por Tests vía Auth.Api/Auth.Infrastructure. Sin score ni mutaciones. Se incorpora una referencia directa **sólo en el proyecto de tests** al mismo core existente, ya restaurado transitivamente, sin cambiar referencias de la app o paquetes. Se retiene el resultado fallido sin confundirlo con ejecución válida.

Baseline real [52116362018](https://github.com/sergteje/Arquitectura/actions/runs/52116362018), SHA `5f6ca7368a3fc7ae5d6550884a46b30e608128ba`, job161150773574, ZIP [17978619709](https://github.com/sergteje/Arquitectura/actions/runs/52116362018/artifacts/17978619709) 678.712 bytes SHA256 `334ded60233e25eabb5f2bbc0d4ce447082f1056a78fd7106a0e619694f3f816`, CRC, checkout, scope, projectRoot, informes y filtro verificados. SDK11/MTP baseline20/20, seleccionados exactamente20 de1440. 20 killed / 4 survived / 1 NoCoverage / 0 timeout / 10 compile-invalid / 5 ignored (20/25 = 80%, 56,256s mutación). Por fichero: PasswordHasher17K/3S/1NC/10CE/5I, RefreshTokenHash1K, AccountRecovery2K/1S.

Tres gaps reales, corregidos únicamente con pruebas: #56 cambia iteración menor a mayor en NeedsRehash; se verifica un hash PBKDF2 histórico sintético de 1.000 iteraciones y exige upgrade (no se reduce el coste productivo). #67 convierte FormatException de Base64 inválido en éxito: dos casos 4-partes válidas salvo salt/key Base64 malformado exigen false. #144 cambia All por Any en forma de token: se rechaza 63 hex + carácter no hex. No credenciales reales, no fuerza bruta ni modificación del algoritmo.

Revalidación final [52117141870](https://github.com/sergteje/Arquitectura/actions/runs/52117141870) SHA `1608ed6926debb309d84b8bacdef3fe28a169bf4`, job161153276767 verde, ZIP [17978939448](https://github.com/sergteje/Arquitectura/actions/runs/52117141870/artifacts/17978939448), 680.525 bytes SHA256 `c1345505038fbaa232993a6e5a17a2069f23066e6a2cba188be845ca53fb4c94`, hash/CRC/XML/JSON/HTML/checkout/scope verificados. Baseline 10+4+5+4=23/23, Stryker selección exacta23/1443, 68,900s mutación.

| Archivo | Killed | Survived | Timeout | NoCoverage | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| PasswordHasher | 19 | 2 | 0 | 0 | 10 | 5 |
| RefreshTokenHash | 1 | 0 | 0 | 0 | 0 | 0 |
| AccountRecovery | 3 | 0 | 0 | 0 | 0 | 0 |
| Total | 23 | 2 | 0 | 0 | 10 | 5 |

**23/25 = 92%**; IDs #56/#67/#144 pasan a Killed (1/2/1 pruebas respectivamente), no NoCoverage/Timeout. No ocultar los dos supervivientes del delimitador `$` (`Prefix + "$"` mutado a `Prefix + ""`): #46 (Verify) acepta el marcador exacto en formatos PBKDF2 normales y los casos malformados estudiados fallan por parsing posterior; un hipotético hash SHA-256 legacy Base64 con ese prefijo sin delimitador podría distinguir las ramas, no se demostró equivalencia ni se busca un preimage/fixture artificial. #49 (NeedsRehash) puede cambiar la respuesta standalone para un marcador malformado con cuatro partes; actualmente se invoca tras Verify exitoso, que no permite ese formato. Para PBKDF2 válido el marcador exacto permanece, legacy Base64 no puede tener `$` y se rehash igual por longitud de partes. No hay camino autenticado reproducido que distinga #49 bajo el contrato actual, no se reclama equivalencia universal. No se toca la guarda. 10 compile-invalid son mutantes de guardas con `out iterations` no asignada de forma compilable (desglose exacto del verifier). 5 ignorados por bloque ya cubierto; fuera del denominador. Esto mide únicamente los 3 archivos/4 clases elegidos, no toda autenticación ni SQL/CAS/SMTP.

La rama de pruebas temporal se conserva con trigger retirado; tooling final sólo workflow_dispatch en master. Pruebas y ProjectReference se integran en PR separada, después el tooling con verificación de paridad de inputs probados y CI ordinaria completa. No repetir mutación si no hay cambio material en inputs.


## Evidencia MUT-02b — handlers Auth y sesiones propias (#316)

Baseline real [52123612888](https://github.com/sergteje/Arquitectura/actions/runs/52123612888), SHA `f3f4324d0d860304a9bc3474d1a8c0942d81e27e` sobre candidato tests #321 verde `1a214b0c8c8e83ad5eb91459d1cfdda8c9294872`, job161173926661, ZIP [17980949334](https://github.com/sergteje/Arquitectura/actions/runs/52123612888/artifacts/17980949334) 679.798 bytes SHA256 `c745373b823c652425887ff1f1e4c9b31ff8aafb36239a15901e49580343f4be`, verificado digest/CRC/XML/JSON/HTML/scope/projectRoot. Baseline 4+5+8+2+1=20/20, selección exacta20/1446, SDK11/MTP/Stryker5.2.0 y auditoría/aislamiento de siempre. 7 killed, 1 survived, 4 NoCoverage, 0 timeout/compile-invalid, 6 ignored → **7/12=58,33%** de válidos generados, 75,891s mutación. AuthHandlers5K/1S/4NC/5I; OwnSessionHandlers2K/1I.

Cinco gaps concretos, sólo tests:
- #23, inversión `!exists` en Register: registro duplicado debe fallar Conflict AUTH_EMAIL_EXISTS sin crear ni emitir tokens; registro nuevo sí crea.
- #25, initializer vacío, y #26, BuildResponse eliminado: éxito de registro verifica identidad/campos/CreatedBy, hash de password verificable (no literal), verificador refresh opaco exacto, user + sessionId no vacíos y el mismo sessionId en persistencia y token, respuesta/caducidades reales; dobles estrictos y claves sintéticas.
- #28, bloque Logout eliminado: revoca exactamente user+sid firmados, true/false de repo idempotente, error de repo mapeado a AUTH_LOGOUT_FAILED, sin otros efectos.
- #32, elimina `token.ThrowIfCancellationRequested()` dentro de ChangePassword Bind. En [ResulTus.Extensions1.10.0 tag 011ca31faf82ce8ade24f8e4e922132b4fc72c9c](https://github.com/sergteje/ResulTus/blob/011ca31faf82ce8ade24f8e4e922132b4fc72c9c/src/ResulTus.Extensions/ResultAsyncExtensions.cs#L81-L95), BindAsync(ValueTask) comprueba cancelación antes de esperar el Result, luego invoca binder sin comprobación adicional; las EnsureAsync previas también comprueban antes de await. Ejercicio determinista: repo de hash actual devuelve TaskCompletionSource pendiente; iniciar handler (guards pre-await), cancelar token, resolver éxito del hash válido, exigir OperationCanceledException y que no se invoque ChangePasswordAsync. No temporizador, carrera ni SQL. Guarda local necesaria y preservada; cancelación .NET excepcional, errores esperados siguen Result/ROP.

Revalidación final [52124453607](https://github.com/sergteje/Arquitectura/actions/runs/52124453607), SHA `a629d1e8f69ccd02425a0a7ba35a4ab8e814952a`, job161176634954 verde, ZIP [17981889289](https://github.com/sergteje/Arquitectura/actions/runs/52124453607/artifacts/17981889289) 686.336 bytes SHA256 `f79aa0c029a1bd24558753b2a11c656ae27384296656e953467d30a1a97a1e8c`, CRC/digest/checkout/scope/projectRoot, XML único por clase todos Pass, JSON per-file y HTML verificados. Baseline 4+6+8+2+1+5=26/26 (se incorpora clase RegisterLogoutCommandHandlerTests al allowlist), selección exacta26/1452; 62,436s mutación. Auditorías y pin sin cambio.

| Archivo | Killed | Survived | Timeout | NoCoverage | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| AuthHandlers | 10 | 0 | 0 | 0 | 0 | 5 |
| OwnSessionHandlers | 2 | 0 | 0 | 0 | 0 | 1 |
| Total | 12 | 0 | 0 | 0 | 0 | 6 |

**12/12 mutantes válidos generados detectados (100% de esta muestra, no de todo Auth/SQL).** Los IDs #23/#25/#26/#28/#32 pasan a Killed, `killedBy` del JSON liga respectivamente 2/1/1/3/1 casos nuevos; el de #32 es exactamente `ChangePasswordCommandHandlerTests.CancellationWhileAwaitingCurrentHash_NeverWritesPassword`. 6 ignorados permanecen fuera del denominador; no score de líneas ni cobertura global. CAS/SQL real, JWT infraestructura, SMTP, caducidad/replay de credenciales y otras fronteras no se mutan aquí y siguen CI Live separada #310. Tests y tooling seriales, prueba temporal retirada, manual-only. El baseline de 02a permanece de su SHA probado; el fact de cancelación amplía la clase que comparte 02a en una ejecución futura, sin alterar retroactivamente cifras ni reclamar revalidación de ese shard.


## Evidencia MUT-02c — recuperación y validación de comandos Auth (#317)

Baseline real [52127183435](https://github.com/sergteje/Arquitectura/actions/runs/52127183435), SHA `e04efc91f652e6c1a36c53b2e5752f54affd6ad7` sobre candidato tests #338 verde `7549c8d565112db535c2384e3566bbfcad423743`, job161185342567, ZIP [17982574056](https://github.com/sergteje/Arquitectura/actions/runs/52127183435/artifacts/17982574056) 694.790 bytes SHA256 `365319ca90cbe8bafd6ce836cc0ea81fddb144b8f47952085bba22b3e27f03a5`, digest/CRC/XML/JSON/HTML/scope/projectRoot verificados. Baseline 4+1+2+2+1+2=12/12, seleccionados exactamente12/1452; SDK11/MTP/Stryker5.2.0 y auditoría/aislamiento intactos. 54 killed /9 survived/0 no coverage/0 timeout/5 compile-invalid/14 ignored → **54/63 =85,71%**, 97,036s mutación. RecoveryHandlers6K/2S/4I; AuthValidators20K/2S/4I; RecoveryValidators15K/2S/4I; OwnSessionValidators13K/3S/5CE/2I.

Nueve gaps reales de contratos y efectos (solamente pruebas, no cambio de producción):
- #10/#17 suprimen cancelación antes de RequestEmailVerification/VerifyEmail. Dos handlers directos con token ya cancelado y mocks estrictos: OperationCanceledException, sin queue ni consumir el verificador. No se convierte cancelación .NET en error de negocio.
- #78/#120/#126 eliminan UserId>0 de verification/list/revoke. `AuthContractValidatorTests.DerivedIdentityMustBePositive` comprueba -1/0 y 1 con el resto válido, error del campo correcto.
- #84 elimina shape/token obligatorio en reset, sin confundirlo con Verify: token vacío, mixto hex+no hex y válido con password sintético adecuado.
- #108 elimina LastName requerido/max100: longitud 0,100,101 y campos restantes válidos; #115 omite CurrentPassword requerido con replacement válido.
- #128 omite CurrentSessionId no vacío en revocación; comando `All` válido excepto sid vacío, error específico y caso de control. Uso de TestValidate existente, no nueva librería ni gate.

Revalidación final [52127885243](https://github.com/sergteje/Arquitectura/actions/runs/52127885243), SHA `fae4bbf43cbe97c86733cde3061bd72179ae1de7`, job161187594340 verde, ZIP [17983393724](https://github.com/sergteje/Arquitectura/actions/runs/52127885243/artifacts/17983393724) 703.512 bytes SHA256 `ce6f015247f6a1dd940098ba07c0d8c1568a5a4b8a0b44675b8079ba03bb9951`, hash/CRC/XML únicos Pass/JSON/HTML/checkout/scope/auditoría verificados. Baseline 6+1+2+2+1+2+11=25/25, selección exacta25/1465, 125,070s mutación. Nuevo allowlist clase AuthContractValidatorTests y dos facts adicionales en AccountRecoveryHandlerTests; no repetir mutation más allá de prueba material.

| Archivo | Killed | Survived | Timeout | NoCoverage | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| AccountRecoveryHandlers | 8 | 0 | 0 | 0 | 0 | 4 |
| AuthValidators | 22 | 0 | 0 | 0 | 0 | 4 |
| AccountRecoveryValidators | 17 | 0 | 0 | 0 | 0 | 4 |
| OwnSessionValidators | 16 | 0 | 0 | 0 | 5 | 2 |
| Total | 63 | 0 | 0 | 0 | 5 | 14 |

**63/63 mutantes válidos generados detectados (100% de esta muestra, no Auth global/SQL).** Los nueve IDs pasan a Killed con `killedBy` exacto: #10 CancelledVerificationRequestNeverQueuesDelivery; #17 CancelledVerifyEmailNeverConsumesVerifier; #78/#120/#126 DerivedIdentityMustBePositive (2 casos cada); #84 ResetRequiresWellFormedAccountTokenBeforePersistence (2); #108 RegisterLastNameIsRequiredAndBounded (2); #115 ChangePasswordRequiresCurrentPassword; #128 RevokeRequiresNonemptyCurrentSignedSession. 5 compile-invalid de patrón de variable `id` no asignada al mutar scope y 14 ignored quedan fuera del denominador; no restar casos sobrevivientes. Código de aplicación inalterado; validación/middleware real SQL, envío SMTP, worker/infra y otros contratos se contabilizan aparte #310. Tests/ref/tooling seriales; se conserva rama temporal sin disparador push, ejecución final manual-only. El baseline histórico de 02a se conserva por SHA, las dos nuevas pruebas de AccountRecoveryHandlerTests cambian su futura selección, no se afirma rerun de 02a.

## Evidencia MUT-03a — precio exacto y custom-field wire/projection (#324)

El proyecto core `Modules.LabRequests` ya era transitivo por Api/Infra en Arquitectura.Tests; igual que Organizations/Auth, se añade referencia **test-only directa** al mismo csproj para el resolver Stryker. No modificación del grafo productivo. El shard fijo `lab-pricing-custom-fields` sólo muta los dos archivos de reglas, y ejecuta las cuatro clases descritas arriba en namespace loopback-only con la misma excepción temporal, pin/auditoría, archive inmutable y validator. Las dos clases Persistence usan mock DbConnection/lector DataTable/parámetros SQL locales para alcanzar las reglas core de proyección real; no miden lock, CAS, transacción ni SQL Server.

Primera prueba real [run 52129134709](https://github.com/sergteje/Arquitectura/actions/runs/52129134709), SHA `9cd0301b563dad36a354d299312b4f0cfcc1dccc`, job161191599591 verde, artifact [17983104200](https://github.com/sergteje/Arquitectura/actions/runs/52129134709/artifacts/17983104200) 723,375 bytes SHA256 `8a089c0df56063ca65c7d975152793c14db285b3c720e44b7cefadcd24c62346` (digest/CRC/checkout/scope/XML/JSON/HTML verificados). Exactos baseline 5 pricing +3 custom+22 repo pricing+10 repo custom=40, Stryker 40/1452; SDK11/MTP/Stryker5.2.0, mutación78.095s. 148 killed/37 survived/2 NoCoverage/0 Timeout/9 CompileError/5 Ignored, 148/187 =79.14%. Pricing27K/9S/1NC/0CE/4I; custom121K/28S/1NC/9CE/1I.

Real gap, cinco Facts añadidos sólo a las clases existentes:
- Precio: max50 líneas válido y unit price zero conservando total exacto, 51/0 líneas rechazo typed; proyección DTO null/mixed/forjada/cantidad no válida no puede escapar ni provocar throw por expected malformed data.
- Custom fields: aceptar justo label120/code32/options1/20/values16/text500 y negar mezcla de entradas válidas e inválidas, distinguir JSON null explícito vs omitido; schema projection 16 activos y 32 totales con includeInactive, empty version sólo cuando vacío, tipos enum/nonenum/options y cada campo/valor, rechazo de versión inválida, ID no canónico y null elemento. Sin cambiar producción, ROP, código ni filtro.

Revalidación final única [run 52130046768](https://github.com/sergteje/Arquitectura/actions/runs/52130046768), SHA `2b93dcd27e75aa0784104c53be46f7e67b32d33f`, job161194495883 verde, artifact [17984416270](https://github.com/sergteje/Arquitectura/actions/runs/52130046768/artifacts/17984416270) 727,993 bytes SHA256 `189a812d528b3ea6cf03581c05f2b9b872427c884ba8523a2b427457b366946d` digest/CRC verificados, exactos checkout/scope XML7+6+22+10 todos Pass, Stryker selección45/1457, JSON/HTML presentes. Mutación69.726s. Mismo proyecto/código productivo, tests-only+referencia directa; cero NoCoverage, 35 válidos antes no detectados ahora Killed (incluidos los dos NoCoverage). HTML oficial y JSON conservados, tests de nuevos Facts asociados por killedBy.

| Archivo | Killed | Survived | Timeout | NoCoverage | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| LabRequestPricingRules | 34 | 3 | 0 | 0 | 0 | 4 |
| LabCustomFieldRules | 149 | 1 | 0 | 0 | 9 | 1 |
| Total | 183 | 4 | 0 | 0 | 9 | 5 |

**183/187 =97.86% de la muestra de mutantes válidos**, no todo backend ni archivo por archivo 100%. Nuevos Killed IDs pricing #209,213,221,233,236,238,241; custom #21,25,29,61,64,65,78,79,93,95,97,100,102,103,104,114,116,121,125,126,127,139,140,144,145,147,154,158. Los 4 supervivientes se mantienen en el denominador:
- #94 custom campo count: condicional maxTotal32 forzado en caso includeInactive=false; la comprobación activa<=16 y All que exige activo cuando no includeInactive ya descartan >16, por lo que resultado observable no cambia. Guard conserva rechazo temprano.
- #222/#226 pricing: `price.TryGetValue` de la pipeline concreta falla con entry null; éxito crea DTO no null (`Map(value=>new LabRequestPriceDto(...))`); success-null/failure con entry no null no son estados alcanzables por esta API. Forzar AND o error branch conserva resultado observable de entradas reales, se mantienen defensas.
- #242 pricing: `Calculate(body,lineCount)` para body no null produce DTO concreto o Failure; TryGetValue false = expected null, true = expected no null. AND→OR no cambia resultado observable en el dominio. No se fabrican Results/dependencias para matar mutantes equivalentes.

Persistencia SQL de schema locks, typed value required bajo lock, transacción, autorización fresh y CAS no se mutan aquí (ver MUT-07 / pruebas Live separadas). PR tests/ref primero, y tooling/ledger después; rama de prueba conserva exactos SHAs, trigger temporal retirado `7c424756173c858866dfe8a78077d32367f1aa79`. No repetir una medición pesada si al integrar se conservan inputs materiales (clases/paths/config/tool) y sólo cambia ledger/selector de otros shards.

## Evidencia MUT-02d — dominio User, errores y redacción explícita (#343)

V1 [52132559185](https://github.com/sergteje/Arquitectura/actions/runs/52132559185), SHA `56c2f6e6f86343a842ab43f006ec9f172dbbcfbf` sobre master `0df3353fe3f20f2a5240e3467f5408a8a4df6ca2` (#341), ZIP [17985645852](https://github.com/sergteje/Arquitectura/actions/runs/52132559185/artifacts/17985645852) 691.363 bytes SHA256 `fa63d42d4c82e90f709a4eeb2b79307b8daf2a5c044fb962769c55b5eca2061a`; digest/CRC/XML/JSON/HTML/scope/projectRoot/94 consultas OSV verificados. 34/34 casos únicos de ocho clases exactas, seleccionados de 1465 casos descubiertos; 0 killed, 5 survived, 1 NoCoverage, demás 0 (todos en User.cs), 49,741s. Los #0–3 cambian inicializadores de identidad/hash a texto no vacío; #4 cambia el default IsActive a false (registro depende de default activo); #5 elimina el nombre interpolado y estaba NoCoverage.

Pruebas sólo de contrato real: `NewUser_StartsWithEmptyIdentityAndUnconfirmedActiveAccount` exige identidad/hash vacíos, activo/no confirmado, optional null; `User_FullNameUsesCurrentFirstAndLastNames` comprueba nombre y actualización; éxito de registro exige activa/no confirmada en entidad persistida además de identidad/hash/sid ya cubiertos. Sin cambio productivo ni gates.

V2 [52133241602](https://github.com/sergteje/Arquitectura/actions/runs/52133241602), SHA `7531539c2a0078fefc31629a4f61e567f90774f2`, job161204786823 éxito, ZIP [17986200460](https://github.com/sergteje/Arquitectura/actions/runs/52133241602/artifacts/17986200460) 692.565 bytes SHA256 `3d45fa8c89e33644d28cb720fc678b30ce8fe3691a1620af25db8a78018cffab`, digest/CRC/XML/JSON/HTML/checkout/scope/auditoría verificados, 36/36 casos únicos Pass (8 clases) seleccionados exactamente de1467, 78,479s. Los seis IDs del JSON pasan a Killed con `killedBy` de los tests reales. Mismos SDK/tool/aislamiento.

| Archivo | Killed | Survived | Timeout | NoCoverage | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| AccountRecoveryContracts | 0 | 0 | 0 | 0 | 0 | 0 |
| SessionManagementContracts | 0 | 0 | 0 | 0 | 0 | 0 |
| User | 6 | 0 | 0 | 0 | 0 | 0 |
| AuthErrors | 0 | 0 | 0 | 0 | 0 | 0 |
| Total | 6 | 0 | 0 | 0 | 0 | 0 |

**6/6 mutantes válidos generados detectados (100% de la muestra User).** Tres rutas exactas presentes en informe con array de mutantes vacío; no se atribuye score a estos contratos. `RecoveryContracts_DoNotFormatRawCredentials` verifica casos de token/password/email sintéticos y `SessionContracts_DoNotFormatOpaqueIdentifiers` la redacción de identificadores opacos en cuatro DTOs/comandos; las expresiones `nameof` concretas no produjeron mutantes. ErrorFactory está declarado mediante atributos/partial y los tests observan códigos/tipos como AUTH_INVALID_CREDENTIALS/Unauthorized, AUTH_EMAIL_EXISTS/Conflict, AUTH_LOGOUT_FAILED/Failure, no se pretende cubrir todos los errores ni mutar el generador del paquete ResulTus. No afirmar toda seguridad o Auth mutado. #310 contabiliza estos tres como revisados con prueba de contrato y evidencia de cero generado.

El baseline de MUT-02b permanece histórico por SHA: los dos facts nuevos añadidos a RegisterLogoutCommandHandlerTests alterará la futura selección pero no su score aceptado. Sin referencias nuevas, sin SQL/CAS/SMTP/JWT infra, credenciales reales, producción o gates modificados. Rama temporal conservada y push retirado; manual-only. Snapshot final aceptado atomizado con cierre de este issue.

## Evidencia MUT-03b — submission/transición Workflow (#325)

Scope manual fijo `lab-request-workflow`: sólo los dos archivos core descritos, las dos clases existentes con strict mocks de usuario/repositorio y ejecución in-process Result/ROP/Workflow. Reutiliza referencia directa test-only de LabRequests; sin cambio a proyecto productivo ni pin/namespace/tool audit. No se mutan SQL, transacciones ni librerías de ResulTus.

Primera prueba real [run 52137827175](https://github.com/sergteje/Arquitectura/actions/runs/52137827175), SHA `fd974d46e22bd38e87d1b4e689b02e918f50bdc6`, job161219516903 verde, artifact [17987801581](https://github.com/sergteje/Arquitectura/actions/runs/52137827175/artifacts/17987801581) 701,191 bytes SHA256 `fa57b4070e6dbad70e9713c245af26ef875de218e6561751d34888d51f838f76` (digest/CRC/checkout/scope/XML/JSON/HTML verificados). Baseline10+14=24 Pass, Stryker24/1470; SDK11/MTP/Stryker5.2.0, mutación44.506s. 44K/2S/37NC/0T/13CE/4I =>44/83 =53.01%. Submission18K/2S/7NC/7CE/1I, Transition26K/0S/30NC/6CE/3I. Los dos supervivientes eran #300 límite inferior de idempotency key (1 carácter) y #325 actor 0 aceptado. NoCoverage: validadores directos de requestId/idempotencyKey/body/version/action y mensajes, allowlists IsAction, IsHistoryAction, IsState no alcanzadas por los tests iniciales.

Corrección tests-only delimitada: se refuerzan dos facts existentes con una clave ASCII de longitud1 válida y actor null/0/-1 (strict no repo), y se añaden tres facts específicos: validadores Submit/Transition, campo y texto de error exactos, body/rowversion, acciones approve/reject/execute; estados persistidos y eventos historia allowlists distintos (draft no evento; created/updated no estado; caso/unknown/null inválido). Los tests de Workflow existentes continúan validando autorización, separación de actor solicitante/submitter, permiso execute separado, version opaca exacta, receipt preflight no rechaza desde snapshot avanzado, propagación error/cancelación, no retry/compensación de SQL. Sin alterar Result/ROP ni sanitizar falsamente un fallo real.

El intento [52138453186](https://github.com/sergteje/Arquitectura/actions/runs/52138453186), SHA `e66dff546f216a83d97e86c7a1482d1ada7f7a58`, falló compilación de la propia prueba porque faltaba declarar actorId (CS0103), antes de seleccionar/ejecutar mutaciones. Reparación estricta de fixture, ningún score atribuido a ese intento ni cambio de propósito.

Revalidación final [run 52138827429](https://github.com/sergteje/Arquitectura/actions/runs/52138827429), SHA `4f8acd361d2989598ead94f1a2d98a9b948a6b19`, job161222692593 verde, artifact [17988395591](https://github.com/sergteje/Arquitectura/actions/runs/52138827429/artifacts/17988395591) 706,279 bytes SHA256 `e7b0d228fb731ebcb09fdb68517fbefda01c8a3429335255a52a285b2baa27fe`, digest/CRC/checkout/scope/XML/JSON/HTML comprobados. Baseline11+16=27 casos todos Pass y Stryker27/1473 exacto. Mutación53.863s. Misma selección/clases/proyecto/paths/seguridad. **39 mutantes válidos adicionales Killed**, todos los supervivientes/NoCoverage del V1.

| Archivo | Killed | Survived | Timeout | NoCoverage | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| LabRequestSubmission | 27 | 0 | 0 | 0 | 7 | 1 |
| LabRequestTransition | 56 | 0 | 0 | 0 | 6 | 3 |
| Total | 83 | 0 | 0 | 0 | 13 | 4 |

IDs ahora Killed submission #300,311–317,325 (9); transición #386,388,398,400–410,412–419,421–428 (30); killedBy IDs del nuevo report asociados a los tests específicos y los facts reforzados. **83/83 =100% sólo de los mutantes válidos generados de esta muestra**, no de todo Workflow/LabRequests ni SQL. Compile-invalid13 y ignored4 siguen fuera del denominador, no se ocultan. SQL unit of work sigue única autoridad de atomic receipt/idempotency, CAS y fresh permission/membership; las suites Live/CI distintas prueban esa frontera, queda MUT-07 pendiente de mutación real. Tests-only y tooling/ledger/baseline se integran en PRs seriales, prueba temporal conservada con trigger retirado `bfa77f5be4fb4fd3cf84f256b9505d4d96aa6a94`; no repetir si inputs materiales exactos.

## Evidencia MUT-02e — contratos, puertos y metadatos declarativos restantes Auth (#344)

Prueba real [52139095057](https://github.com/sergteje/Arquitectura/actions/runs/52139095057), SHA `c383574243cebe61095a8858103f3a970211df3f` sobre candidato tests #346 verde `7197b55f488696553f0d89fff44dee8a186ef56d`, job161223570054 éxito; ZIP [17988225938](https://github.com/sergteje/Arquitectura/actions/runs/52139095057/artifacts/17988225938) 683.209 bytes SHA256 `0f13dac5eb5425df0d305803b45266042e630fc8a431ac6bbbad1c22f01da252`. CRC/digest/checkout/scope/projectRoot/JSON/HTML verificados; auditoría 94 consultas OSV, SDK/tool/aislamiento intactos. Cinco XML de clases exactas, 22/22 casos únicos Pass, selección MTP real 22 de1472, 46,739s. No hay mutadores generados en ninguna de las cinco rutas y cada ruta está materializada en JSON con array vacío; fuera de scope sólo Ignored.

| Archivo | Killed | Survived | Timeout | NoCoverage | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| AuthCommands | 0 | 0 | 0 | 0 | 0 | 0 |
| AuthDtos | 0 | 0 | 0 | 0 | 0 | 0 |
| IUserRepository | 0 | 0 | 0 | 0 | 0 | 0 |
| IJwtTokenService | 0 | 0 | 0 | 0 | 0 | 0 |
| AssemblyInfo | 0 | 0 | 0 | 0 | 0 | 0 |

**Score null** (0/0, sin mutadores válidos); sólo cinco archivos revisados, no mutados. No se altera validador para aprobar un resultado ausente o inventar un 100%. Razones específicas:
- AuthCommands: records ICommand y constante del claim compartido. Login/registro/logout/password change recorren comandos reales; OwnSessionEndpointTests emite JWT firmado con sid sintético, rechaza token sin sid/vacío antes de repo y acepta sid correcto. Comprueba coherencia emisión/consumo, no estabilidad literal frente a consumidores externos.
- AuthDtos: records de datos y UserDto.EmailConfirmed init sin lógica propia. Login/registro verifican respuesta y proyección identidad/tokens; PasswordChangeBoundaryTests payload/transport. No se afirma que todas las solicitudes/DTOs tengan redacción explícita.
- IUserRepository: interfaz y record SessionIdentity, enum SessionRevocationOutcome. Login refresh usa SessionIdentity devuelta por RotateRefreshTokenAsync; mocks de registro/logout y OwnSessionHandlerTests mapean cinco outcomes incl desconocido sin throw. SQL material, CAS y códigos persistidos reales quedan fuera del shard, con CI Live separada #310.
- IJwtTokenService: interfaz + TokenIdentity, sin implementación de emisión/validación. Login/refresh/registro verifican contrato del token y sesión con mocks; OwnSessionEndpointTests usa servicio resuelto y JWT firmado efímero in-memory. No se atribuye mutación al adaptador JWT ni se garantiza que cada miembro del puerto esté ejecutado.
- AssemblyInfo: atributo InternalsVisibleTo del proyecto test; compilación y llamada a PasswordHasher.Verify interno en RegisterLogoutCommandHandlerTests prueban acceso. No hay cuerpo ejecutable.

Con #315/#316/#317/#343 y éste, **18/18 rutas de Modules.Auth core contabilizadas**, 10 con mutantes válidos y 8 revisadas sin mutadores generados; no Auth.Api/Infrastructure, ni seguridad global, ni generalización de score de otro shard. Gate normal intacto, no test/ref/productivo nuevo ni reejecución innecesaria; evidencia aceptada por SHA histórico. Rama temporal conservada y push retirado, manual-only. No SQL, Redis, SMTP, producción, credenciales reales ni servicios externos.


## Evidencia MUT-03c — validación/servicio/historial/auditoría (#326)

Scope manual fijo `lab-request-service-validation` sobre los cuatro archivos core y cuatro clases descritos. Strict mock ICurrentUser/ILabRequestRepository y el test directo NumberFormat del grupo DocumentSeries (también prueba otro core, pero **sólo** se muta LabRequests). Mismo pin/namespace/tool audit/JSON fijo, MTP FQN exactos y referencia core test-only previa. Ningún código productivo, paquete, SQL, servicios o gate alterado.

V1 [run 52142510792](https://github.com/sergteje/Arquitectura/actions/runs/52142510792), SHA `76de65cd6c18ff1f4e4a7ce518fc71b41835da7e`, job161234513137 verde, artifact [17987994672](https://github.com/sergteje/Arquitectura/actions/runs/52142510792/artifacts/17987994672) 710,552 bytes SHA256 `5e7930399815c1973132686c194b2d2042cea6cd8384220dc4fc200e0cfd5dd6` digest/CRC/checkout/scope/XML/JSON/HTML verificados. Baseline14 DocumentSeries+1 custom service+2 history+5 request=22 Pass, Stryker22/1475; mutación67.879s. 100K/17S/47NC/0T/5CE/7I, 100/164=60.98%. Rules/Validators40K/7S/34NC/6I; Service39K/7S/5CE; Audit21K/3S/13NC/1I; Handlers cero generados.

Gaps concretos detectados: límites válidos subject/text200, notes1000, 50 líneas, doc19/prefix 12 y formato hyphen permitido, mezcla inválida de prefijo/hex/lines; límites superiores de paginación y mínimo1 de history/audit; update id0 rechaza sin I/O; create custom inactive rechazo y update inactive permitido exacto CAS; validadores directos de list/get/history/create/update/audit no ejercitados (campos, mensajes, optional filters positivos y action exacta). Se añaden **cinco Facts** en clases existentes para reglas/validadores, cuatro filas InlineData reales de representación de documento, y se refuerzan strict mocks/facts existentes para maxPage/maxPageSize y min history, update id0/version malformada y mixed lines, create inactive no repo y update inactive con mismo schema CAS. El prefijo interno hyphen es formato admitido, no mutante artificial. No cambio de producción ni patrón Result/ROP; validación y autorización SQL siguen bajo su propia frontera.

V2 único [run 52143422847](https://github.com/sergteje/Arquitectura/actions/runs/52143422847), SHA `edcc9f2eef2f94b75765f848e6530b9d0ee674d7`, job161237441531 verde, artifact [17988998237](https://github.com/sergteje/Arquitectura/actions/runs/52143422847/artifacts/17988998237) 720,371 bytes SHA256 `508a4b5cf890bbb715968051477e073219d531c0139c6da86906ade0f599306b` digest/CRC/checkout/scope/XML/JSON/HTML comprobados. Exactos baseline DocumentSeries18+custom service1+history3+request9=31 Pass, MTP31/1484, mutación74.495s. No cambio del selector ni código productivo ni herramienta.

| Archivo | Killed | Survived | Timeout | NoCoverage | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| LabRequestValidators | 81 | 0 | 0 | 0 | 0 | 6 |
| LabRequestService | 46 | 0 | 0 | 0 | 5 | 0 |
| LabRequestHandlers | 0 | 0 | 0 | 0 | 0 | 0 |
| LabRequestAuditHandlers | 37 | 0 | 0 | 0 | 0 | 1 |
| Total | 164 | 0 | 0 | 0 | 5 | 7 |

**164/164 mutantes válidos generados detectados (100% de la muestra)**; 64 adicionales antes S/NC ahora Killed. IDs Audit #176,179,182,192–204 (16); Service #252,258,270,273,282,283,287 (7); Validators #457,470,473,476,482,489,490,498,500,501,503–505,507–509,511–522,524–527,529–537 (41). KilledBy del JSON une pruebas concretas nuevas/reforzadas. CE5/I7 se excluyen sólo como reportado. `LabRequestHandlers.cs` son wrappers Result→RequestError; report incluye archivo y **0 mutantes generados**, tests reales de handlers conservan identidad BIGINT, actor, errores y repo; ledger revisado/sin mutantes, no score inventado. SQL fresh membership/authorization, locks/transaction/CAS y consultas SQL reales no se mutan aquí, siguen MUT-07/live.

Tests-only y tooling/ledger/baseline se integran serial; prueba temporal conservada y trigger retirado `9fcb7b6a4e2088e81da19f630ba5539307092862`. No repetir mutation pesada si blobs productivos/test y selector/config/material inputs permanecen exactos; baseline histórico conserva su SHA exacto.


## Evidencia MUT-03d — trazabilidad de solicitudes (#327)

Scope fijo manual `lab-request-trace`, únicamente `Features/LabRequestTrace.cs` (servicio, handlers y validators) y FQN exacto `Arquitectura.Tests.Modules.LabRequestTraceTests`. Sin cambio productivo, referencia o dependencia; misma excepción temporal y aislamiento #310. La referencia test-only al core ya existe. Los tres Facts nuevos conservan el Fact original; agregan actor null/cero/negativo, identidad de solicitud y OtherId, tipos de enlace malformados y version hexadecimal inválida, no I/O para errores esperados; exactos BIGINT, todas las clases de enlace y par de versiones, token/error Result original, conflicto de adjunto y validación directa de campo. Se respeta el contrato optional del validator para Kind null: el service rechaza null explícitamente, no se introduce una expectación artificial. No se toca Result+ROP.

Prueba [run 52145549538](https://github.com/sergteje/Arquitectura/actions/runs/52145549538), SHA `cd90a635eb532bb7440a8af50b21d9e28e7afb44`, job161244202154 verde, artifact [17989528701](https://github.com/sergteje/Arquitectura/actions/runs/52145549538/artifacts/17989528701) 688,591 bytes SHA256 `a068ceb3415d6187db177007ed5f633cb33848f01c21d9b9a4c77c458b318516` (digest/CRC/checkout/scope/XML/JSON/HTML verificados); baseline 4 Pass de una clase exacta, selección Stryker 4/1478, mutación 48.7471772s. Test blob `c9440abf57e1127066fe61a529111b0fb678d04f`, fuente `51b857070d3fb0bb8659360a3ae113a88f8afb0c` e inputs materiales (`Modules.LabRequests.csproj`, `Arquitectura.Tests.csproj`, props/packages/SDK, reglas, contratos, puertos y errores) verificados iguales antes de integrar.

| Archivo | Killed | Survived | Timeout | NoCoverage | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| LabRequestTrace.cs | 44 | 0 | 0 | 0 | 7 | 3 |

**44/44 mutantes válidos (100% de la muestra)**. CE7/I3 excluidos sólo de denominador válido como reportados. No score global ni cobertura SQL: scope bilateral, rowversion/CAS, ciclos de relación, atomicidad, permisos de documentos y persistencia real siguen siendo frontera MUT-07/live. No afirmar rerun en master posterior; las pruebas-only de #378 integraron exactamente el blob probado, después este tooling/ledger manual-only conserva evidencia histórica. No push trigger de prueba, sin ejecución pesada automática en PR.


## Evidencia MUT-03e — Weather core (#328)

Scope manual fijo `weather-core`, cuatro archivos de núcleo; selector FQN exacto `Arquitectura.Tests.Modules.WeatherCommandValidatorTests`, `Arquitectura.Tests.Modules.WeatherForecastHandlerTests`, `Arquitectura.Tests.Modules.WeatherForecastMapperTests`, `Arquitectura.Tests.Mediator.ContractValidationGoldenTests`. Direct test-only core ref a proyecto ya transitivo; no paquetes, cambios productivos, ni servicios externos. Un Fact añade fecha UTC hoy (reintento sólo por rollover de día) y temperatura -100/100, resumen500. No ajuste artificial del comportamiento productivo.

Prueba anterior [52151063183](https://github.com/sergteje/Arquitectura/actions/runs/52151063183) SHA `527c81a15c96e72b984cb013320d16988f33ac57`, 30 seleccionados de1485,41K/1S/0NC/0T/0CE/5I; deja de ser el baseline aceptable después del cambio de semántica y tests de lectura fresh #377. Cuatro fuentes mutadas siguen byte-identical; se repite por el contrato WeatherQueries y la clase de handlers cambiados, sin reemplazar los casos nuevos.

Prueba final real [run 52191416394](https://github.com/sergteje/Arquitectura/actions/runs/52191416394), head `99b04293bc0acaaf97bc450be1d75a31e4d23cd4`, job161391788505 success; [artifact18008163382](https://github.com/sergteje/Arquitectura/actions/runs/52191416394/artifacts/18008163382) 694052 bytes, SHA256 `c6e6e95d11e28c4c5f3fe6529970cc4d91af4d799e5135c79e7f814d5c891a8a`, ZIP/CRC/digest/checkout/scope/XML/JSON/HTML verificados. Exactos 12 validator+15 handler+5 mapper+1 golden =33 baseline Pass, Stryker33/1488,41.3355117s. Scope verifica adicionalmente WeatherQueries; no mutado.

| Archivo | Killed | Survived | Timeout | NoCoverage | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| WeatherForecastValidators | 31 | 0 | 0 | 0 | 0 | 4 |
| WeatherForecastHandlers | 6 | 0 | 0 | 0 | 0 | 1 |
| WeatherVersion | 4 | 1 | 0 | 0 | 0 | 0 |
| WeatherForecastMapper | 0 | 0 | 0 | 0 | 0 | 0 |
| Total | 41 | 1 | 0 | 0 | 0 | 5 |

**41/42 mutantes válidos detectados (97,62% de esta muestra)**. Superviviente WeatherVersion #53 modifica string fallback null, pero el branch inválido ya devuelve el mismo Error tipado; observacionalmente equivalente en este flujo, se conserva en denominador. Los 5 ignored fuera del denominador. Mapper incluido con 0 mutantes generados; cinco tests reales de mapping, no score inventado. No se afirma SQL CAS/version, Redis live, recuperación ni autorización de infraestructura mutadas (MUT-07/live). Prueba temporal conservada y trigger retirado `076071b99faae513d09768bd8d35f98c2a1d7f25` sin force/delete. Baseline aceptado conserva SHA histórico exacto; no se reejecuta si entradas productivas/test/config permanecen exactas.


### MUT-04a — invitaciones multiempresa (#330)

[Run 52149934854](https://github.com/sergteje/Arquitectura/actions/runs/52149934854), commit `4dc82f9defe0f8ad90b65db7318193600397370f`, artefacto `17990849915`, SHA256 `ff13bdfb42cbf419bbc54a9a71fb88aadd22ad5a8f98e2a353b180fa9b5b181d` (685371 bytes, checksum/CRC/XML/JSON/HTML verificados en la prueba). Baseline y selección exacta 6/6 de1475; 32 K / 0 S / 0 NC / 0 T /17 CE /0 I, 32/32 mutantes válidos (100%),40,484s. OrganizationInvitations 30K/17 CE, OrganizationInvitationContracts 2K, OrganizationInvitationHandlers cero mutantes generados (forwarders revisados con pruebas de contrato, sin score). Refuerzo real: los diagnósticos de emisión y aceptación no contienen el token y preservan IDs no secretos/marcador de redacción. No se afirma prueba de SQL, transacciones ni todo el módulo; los compile-invalid quedan fuera del denominador. Snapshot histórico del SHA de prueba, sin rerun retrospectivo.

### MUT-04b — configuración y series documentales (#331)

MUT-04b #331 final: [run 52151489490](https://github.com/sergteje/Arquitectura/actions/runs/52151489490), head `58a2bac15903bf25b3111c0887322f1f35e78db2`, job161263223751, ZIP17992333850 SHA256 `7a7776cb832cf32d873c7f520bdf838e95c1d93b75a9acaff2ba8d8ba6b04dd4` (digest/CRC/XML/JSON/HTML/checkout/scope verificados), 28/28 de1493, 80.6179297s, 44K/0S/0NC/0T/23CE/0I=44/44 válidos (100%). Settings19K/13CE, Series25K/10CE, SettingsHandlers cero generados sin score. Nueve casos adicionales y refuerzos respecto de la primera prueba (25/44, 56.82%) comprueban paginado/null/branch/year, actor/BIGINT/flags, prefijos 1–12 y hex/versiones; 19 mutantes antes no detectados ahora Killed. No SQL/CAS/locks/series reales; código productivo intacto. Los tests exactos se integraron primero (#384); tooling/baseline se integra después, preservando SHA histórico y sin repetir mutación si paridad exacta.

| Archivo | Killed | Survived | NoCoverage | Timeout | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| OrganizationSettingsService.cs | 19 | 0 | 0 | 0 | 13 | 0 |
| OrganizationSettingsHandlers.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| DocumentSeriesService.cs | 25 | 0 | 0 | 0 | 10 | 0 |
| Total | 44 | 0 | 0 | 0 | 23 | 0 |

100% de la muestra válida; no un score global de Organizations. Los handlers de forwarding se revisan por su contrato real y no se les atribuye porcentaje. Artefacto 700.272 bytes, baseline 4 Settings +24 Series, Stryker 28/1493, tiempo 80.6179297s. La ejecución histórica de #326 conserva los 18 casos de DocumentSeries del momento de ese proof; los 24 actuales no implican un rerun de aquel shard. La rama de prueba conserva su historia y el disparador temporal fue retirado.

### MUT-04c — panel de trabajos (#332)

MUT-04c #332 final: [run 52191341418](https://github.com/sergteje/Arquitectura/actions/runs/52191341418), head `512248062ec3298697d5a0298edd2ea9b84f21fb`, job161391544357, ZIP18009370178 SHA256 `fa86e2339f4fb7c9e7da9ce9604fbae4ccd6badc3c44c59bd8a18362c8bcc9dd` (digest/CRC/XML/JSON/HTML/checkout/scope verificados), 17/17 de1491, 49.4344799s, 23K/0S/0NC/0T/8CE/2I=23/23 válidos (100%). V1 [52154968498](https://github.com/sergteje/Arquitectura/actions/runs/52154968498) exacta87cec93, ZIP17993743614 SHA256 `3e4db3faf85399ccf51fde99a41b4f486ef3c98c8b434e1a0437755c27bd82d0`, 13/13 de1484, 17K/6S/0NC/0T/8CE/2I=73,91%. V2 [52173903385](https://github.com/sergteje/Arquitectura/actions/runs/52173903385) exact5b74e8b5 falló compilación RESULT008 (await Result descartado en dos pruebas de cancelación); no se computó score. V3 consume ambos Results y conserva pruebas reales: cancelación ya pedida antes de acceso, límites inclusivos page/size y actor cero. Los seis gaps observados quedaron killed. OrganizationJobErrors cero generados revisado por códigos públicos, sin score. No mutación de SQL/locks/cancelación PDF durable ni Hangfire. Tests exactos primero (#386), tooling/baseline después; sin rerun retrospectivo.

| Archivo | Killed | Survived | NoCoverage | Timeout | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| OrganizationJobPanel.cs | 23 | 0 | 0 | 0 | 8 | 2 |
| OrganizationJobErrors.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| Total | 23 | 0 | 0 | 0 | 8 | 2 |

100% de la muestra válida, no score del módulo ni de archivos declarativos. ZIP 690.122 bytes; xUnit 17 casos únicos all Pass, MTP17/1491. Las ramas de proof conservan trazabilidad; triggers retirados.

## Evidencia MUT-04a DataTable — reglas de consulta y compatibilidad GroupBy (#333)

Scope manual fijo `datatable-query-rules`: tres archivos core, tres clases de pruebas MTP exactas. Referencia directa test-only al proyecto Modules.DataTable ya transitivo; no cambio de producción o dependencia nueva. Sin mutar SQL, resultados de ordenación/agrupación, ejecución real de providers ni seguridad/ámbito SQL; los mocks y ThrowingConnectionFactory ejercitan contratos y fallos antes de I/O.

- V1 [52173826986](https://github.com/sergteje/Arquitectura/actions/runs/52173826986) SHA `0c01a6ea1f045b4c5ce5591d45342c9ef6f6f2b2`, job161334960043, ZIP18000404253 786829 bytes SHA256 `cde89620ea7b720209e3cbb324f801d69dea3e69650971b579069229b4149ff6`, 54/54 Pass exactamente seleccionadas de1484, 209K/37S/34NC/0T/61CE/35I=74.64%,62.3739333s.
- V2 [52191726320](https://github.com/sergteje/Arquitectura/actions/runs/52191726320) SHA `684c466c7713015f0c1bb57fb3ebe4292d05a526`, job161392787263, ZIP18008876526 817272 bytes SHA256 `dee0d410d7456895c3ca226d0819f79105f519c8ae3336e2362e17e4dd5d766c` 83/83 Pass exactas seleccionadas de1516, 270K/2S/8NC/0T/61CE/35I=96.43%,59.6926971s. Regresión de límites de página/grupos/ruta/precedencia, política parcial de columnas ocultas, validación de errores estables, normalización y roundtrip JSON, tipos y aliases, valores array y decimal, presupuesto JSON exacto32768 y límite global de nodos AND/OR. Pruebas exclusivamente de contratos reales.
- V3 final [52192129016](https://github.com/sergteje/Arquitectura/actions/runs/52192129016) SHA `fc76d1b669ff42445cce85fb8234ecdacc04cf97`, job161394086602, [ZIP18009195916](https://github.com/sergteje/Arquitectura/actions/runs/52192129016/artifacts/18009195916) 817805 bytes SHA256 `e83ac9c1afdba9d9f25e952cc365e23e5a3421dbb82c25806e5492b428debd3a`, expiry2027-01-04T00:05:47Z, exactos 48 DataTableDataProbeTests+19 DataTableGridDataTests+17 LabRequestScopedGridTests=84 únicos Pass; Stryker84/1517,62.7162595s. La única adición V3 es fila positiva unary Summary isNotEmpty, mutante #829 ahora Killed. Descarga, SHA/CRC, checkout/scope/projectRoot/JSON/HTML/XML verificados; fuera de scope sólo Ignored.

| Archivo | Killed | Survived | Timeout | NoCoverage | CompileError | Ignored |
|---|---:|---:|---:|---:|---:|---:|
| DataTableQueryRules | 227 | 1 | 0 | 0 | 61 | 20 |
| DataTableGroupByRules | 18 | 0 | 0 | 1 | 0 | 5 |
| GroupByJsonConverter | 26 | 0 | 0 | 7 | 0 | 10 |
| Total | 271 | 1 | 0 | 8 | 61 | 35 |

**271/280 mutantes válidos detectados (96.79%)**; #809 (`group.Groups.Count >= remainingGroups` → `>`) equivalente observable cuando hay igualdad: la recursión agota el presupuesto y rechaza el último hijo, sin ejecución del provider. Conservado en denominador. NC #517 guardia de null excluida por los dos validadores de consulta y vista; converter #81/#116/#117: System.Text.Json por defecto no llama al converter en lectura/escritura null; #85/#105: token String no puede producir GetString null (fallback defensivo); #111/#112: en JSON truncado el reader final falla antes de devolver false, la ruta de streaming no-final no pertenece al consumidor serializer. No tests artificiales para estas ramas, las ocho se conservan en denominador. CE/I se excluyen sólo como reportado. Todos los archivos productivos y bases de tests iniciales idénticos entre V1 y base V2/V3 tras #377.

Ramas de prueba preservadas, disparadores retirados sin force: V1 `7301e90984d7a86f72063206b6d32f94049cdee6`, V2 `4a55cbf93280f8f7d7213743a14a18c3b553d301`, V3 `91698b84e27278c8d30f3c4ff0f3bb49adf7506f`; no runs nuevos por retiro. Las pruebas exactas y referencia test-only se integraron primero #388; tooling/ledger/baseline posterior, paridad de blobs y full CI en master vigente. Este score no es global.

## Evidencia MUT-04b DataTable — catálogo, agregados, registro y ejecución (#334)

V1 [run 52211124266](https://github.com/sergteje/Arquitectura/actions/runs/52211124266), exacto b74de807c4c94de9c63a0146c091908572462fd8, job161455053935, ZIP18016266982 de 774.976 bytes, SHA256 `2b91c2a5868bf116369c3ac86022ab3288f3a59cb50061814781d4ff3fd0c215`, 81/81 de1534, 79.8250496s; 60K/30S/10NC/0T/37CE/5I = 60/100 válidos. ZIP/CRC/XML/JSON/HTML verificados.

V2 [run 52211762689](https://github.com/sergteje/Arquitectura/actions/runs/52211762689), exacto f5a097545f69ab602b8a3f4f8b4f9749b109f69f, job161457091202, ZIP18016438029 de 779.211 bytes, SHA256 `7825b7ac0229ba7963bb8750f7e0f99195aa51256d0d49e02b89e24629101e54`; digest/CRC/XML/JSON/HTML/checkout/scope verificados, seis clases y 84 casos únicos Pass, selección84/1537; 56.5844339s de mutación.

| Archivo | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DataTableOperators.cs | 51 | 0 | 0 | 0 | 3 | 0 |
| GridAggregatePlan.cs | 9 | 0 | 0 | 0 | 25 | 0 |
| GridDataProviderRegistry.cs | 10 | 0 | 0 | 0 | 0 | 2 |
| DataTableDefinitionHandlers.cs | 19 | 0 | 0 | 0 | 4 | 2 |
| DataTableGridDataHandlers.cs | 11 | 0 | 0 | 0 | 5 | 1 |
| Total | 100 | 0 | 0 | 0 | 37 | 5 |

100/100 mutantes válidos sólo de estos cinco archivos. Se amplió el contrato público de operadores y se añadieron tres pruebas reales: registro de proveedores compartidos/protegidos, agregados sobre alias/metadatos y ejecución con ámbito, actor/token exactos, límites y sin fallback global. No se mutan SQL, proveedores reales ni autorización SQL. Los 40 pendientes quedaron detectados; invalidos/ignorados excluidos del denominador. Pruebas integradas primero (#390), herramientas/snapshot después; sin rerun retrospectivo. Triggers temporales retirados por avance de sus ramas.

## Evidencia MUT-04c DataTable — preferencias, vistas y propiedad (#335)

V1 [run 52250333514](https://github.com/sergteje/Arquitectura/actions/runs/52250333514), SHA `62c24a65699bfb50068a03ad058d85f3cd5a9651`, job161579892372, ZIP18031277283 de 806.591 bytes, SHA256 `be87a8390e3254d3d1c4078ebae61bc34d84cc453bda664ae689486c8aab2962`, expiry2027-01-04T07:46:19Z, 90/90 Pass (29 preferencias +43 vistas +18 scoped), Stryker90/1574,62.3583459s. 110K/58S/52NC/0T/87CE/12I = **110/220 (50%)**. Preferencias Rules38K/10S/29CE, ViewRules44K/10S/37CE, Preferencias Handlers10K/12S/15NC/7CE/4I, ViewsHandlers18K/26S/37NC/14CE/8I. Igual que el precedente MUT-01a (#311), xUnit/MTP requiere inputs serializables para descubrimiento individual: se preservan literalmente los 16+23 constructores DTO originales y todas sus aserciones; sólo se exponen nombres primitivos InlineData. Sin rebajar el filtro ni el verificador.

V2 final [run 52251124763](https://github.com/sergteje/Arquitectura/actions/runs/52251124763), SHA `699e546fcc1011f616b91c5041bdfed6182c1408`, job161582410318, [ZIP18031758142](https://github.com/sergteje/Arquitectura/actions/runs/52251124763/artifacts/18031758142) de 828.974 bytes SHA256 `13e4c47a9c6378ca4e8f376a8daecad63503fd82e1027249f314864ad5943f83`, expiry2027-01-04T07:51:59Z. Ambos artefactos descargados, SHA/CRC/checkout/scope/projectRoot/JSON/HTML/XML verificados; V2 109 casos únicos Pass (33+50+26), Stryker109/1593,68.2774870s.

| Archivo | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DataTablePreferencesRules.cs | 43 | 5 | 0 | 0 | 29 | 0 |
| DataTableViewRules.cs | 49 | 5 | 0 | 0 | 37 | 0 |
| DataTablePreferencesHandlers.cs | 37 | 0 | 0 | 0 | 7 | 4 |
| DataTableViewsHandlers.cs | 81 | 0 | 0 | 0 | 14 | 8 |
| Total | 210 | 10 | 0 | 0 | 87 | 12 |

**210/220 mutantes válidos detectados (95.45%)**, 0 NoCoverage/timeouts. Los 19 nuevos casos de contrato público (4 preferencias, 7 vistas y 8 scoped) incluyen densidades/pin documentados, límites inclusivos de página/ancho y ancho cero sin mínimo, filtros sólo anidados válidos e inválidos, tabla no registrada y definición vacía. Nueve handlers reales fail-closed con seis combinaciones de identidad/ámbito inválido o servicio ausente y éxitos con actor, revisión, payload, operación, id y token exactos; mocks estrictos, sin fallback global. Se detectaron los 100 mutantes no estáticos pendientes.

Los 10 supervivientes son mutaciones de literales `comfortable`, `compact`, `spacious`, `left`, `right` → `""` de colecciones estáticas: IDs #537–#541 en PreferencesRules y #1294–#1298 en ViewRules. Las pruebas públicas positivas guardan cada densidad y ambos pines, incluido `RIGHT`, con persistencia estricta y resultado exacto. El JSON marca `static=true` y `killedBy=[]`; el log MTP informa `Aggregate coverage capture complete: ... 0 static mutations`, prueba los mutantes contra `(all) tests` y cambia el ID activo vía fichero memory-mapped en el runner reutilizado. Posible límite de inicialización estática de esta combinación Stryker/MTP, no equivalencia demostrada; no se añaden llamadas artificiales ni se descuentan esos diez del denominador. CE/I se excluyen sólo como reportado. Sin mutar SQL, CAS, transacciones, proveedor real o autorización SQL. Pruebas exactas integradas primero (#413), tooling/ledger después; paridad de los cuatro targets, tres tests, proyecto core/test, helper ThrowingConnectionFactory, global.json, props y metadatos de auditoría con el proof. No rerun retrospectivo ni score de todo DataTable/backend; el baseline histórico #334 conserva sus 18 casos scoped del SHA de aquel proof, no los 26 actuales.

Ramas de prueba preservadas, disparadores retirados sin force: V1 `ca0de7f6798f558e9276ac0fa75a195c44524929`, V2 `8619caaa45f1ca68899150d520511a614a24bdf0`, sin nuevos runs por retiro. Workflow permanente dispatch manual desde master con selector cerrado y el pin/aislamiento de siempre.

## Evidencia MUT-04d DataTable — contratos de exportación, selección y readiness scoped (#336)

V1 [run 52256640215](https://github.com/sergteje/Arquitectura/actions/runs/52256640215), SHA `fb3b20d4e8f56554efcb8b763803919f999a2d8b`, tree `195270ed49d0823e432e8209590115a03a69921e`, job161600254913, ZIP18034586007 799267 bytes SHA256 `16b397d6fe3e4aa8ed8c5e5b15fd600f59cdd11fe3e7682773fa2f3564f85ae8`, expiry2027-01-04T08:29:26Z. 53/53 únicos Pass, selección53/1593: **110K/51S/9NC/0T/43CE/22I = 110/170 (64.71%)**. Extracción byte-idéntica de 35 casos puros (29 global, 1 scoped, 5 payload) desde clases mixtas; se conservan todos los demás casos y las 18 pruebas de política/exposición/golden, sin cambios de comportamiento. V1 por archivo (K/S/NC/T/CE/I): DTO 1/9/0/0/1/5; Shape 12/5/3/0/16/2; Payload 11/2/1/0/4/3; Create 56/9/1/0/18/8; Status 30/26/4/0/4/4.

V2 final [run 52258554536](https://github.com/sergteje/Arquitectura/actions/runs/52258554536), SHA `662f1d3f0c36b885cbb1c7f47dadade95dc27c80`, tree `9b575032b4bda1d905bfa511915910043a0836dd`, job161606523523, [ZIP18034861607](https://github.com/sergteje/Arquitectura/actions/runs/52258554536/artifacts/18034861607) 833285 bytes SHA256 `fa49605d1f591012dc0890fe9822fe2a5bd651b90f9abd10e2fd1ad178473298`, expiry2027-01-04T08:42:26Z. Ambos ZIP descargados, SHA256/CRC (26 entradas)/XML/JSON/HTML/checkout/scope/projectRoot verificados. V2 102 únicos Pass en seis clases (57/16/11/5/12/1); Stryker102/1642,93.1979948s, SDK11.0.101 y Stryker5.2.0. Los 49 casos nuevos preservan V1 y prueban presencia explícita null/false vs omisión, defaults y formato sensible a mayúsculas, límites/shape reales, contenido JSON persistido, filtros heredados y status/download privados con actor/organización/filename/token exactos, fallos sin fallback global, flujo listo en MemoryStream.

| Archivo | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DataTableDtos.cs | 10 | 0 | 0 | 0 | 1 | 5 |
| DataTableExportShapeRules.cs | 17 | 1 | 2 | 0 | 16 | 2 |
| ExportFilterPayload.cs | 14 | 0 | 0 | 0 | 4 | 3 |
| DataTableHandlers.cs | 64 | 1 | 1 | 0 | 18 | 8 |
| DataTableExportStatusHandlers.cs | 56 | 4 | 0 | 0 | 4 | 4 |
| Total | 161 | 6 | 3 | 0 | 43 | 22 |

**161/170 mutantes válidos detectados (94.71%)**, +51 detectados y mismo denominador. Se conservan seis supervivientes y tres NC:
- Status #163/#181/#206/#214: comparación de UTC al tick exacto (`>` frente a `>=`), sin reloj determinista de producto; no forzar igualdad mediante manipulación del tiempo.
- Create #308: fallback null de deserializador tras guardia de JSON Array; el deserializador por defecto no devuelve null en esa ruta. Equivalencia observable.
- Shape #512: catch de malformed array cambia el booleano, pero el resultado out sigue null y la regla pública exige lista no nula; resultado del validador inalterado.
- NC Create #255: guardia defensiva de response null tras éxito de repositorio, fuera de contrato no nulo; no construir éxito inválido.
- NC Shape #495/#508: fallbacks de no-array protegidos por IsFilterArray en los consumidores reales.
Los nueve permanecen en denominador; CE/I excluidos sólo según reporte. Sin mutar SQL, cola Hangfire durable, almacenamiento/archivos reales, host o autorización de infraestructura. Se encontró un defecto independiente de readiness scoped (formato no soportado + filename null) registrado en #415: esta prueba histórica es anterior a su corrección y no representa el score tras aquel cambio.

Tests exactos integrados primero (#416); diff del master `0863d8e8f534a775356c2823c1a1aaf7fe2dc06e` frente al proof V2 contiene sólo las tres rutas de tooling y workflow temporal. Todo código productivo, tests/helpers, proyectos, props, SDK y auditoría idénticos; tooling/ledger después, sin rerun retrospectivo. Ramas de prueba preservadas: retiro V1 `7436c7879b3d9e8dd4797d8da9c4e2d5ec37130e`, V2 `e3b5592c904d20621661b5515b453aa59fb91454`, no runs nuevos por retiro. Workflow permanente dispatch manual desde master con selector cerrado, pin/aislamiento sin cambios.

### Revalidación MUT-04d tras #415/#418 — readiness scoped

[Run 52267744750](https://github.com/sergteje/Arquitectura/actions/runs/52267744750) exacto `87eb9df8b33dd24414d112c09197963a39813193`, tree `6d74791060e1014bc013ee34696b546052f3624e`, parent master `b6706fe87c8c1173024dab66007056646e8931f4`, job161636814179, [ZIP18039211865](https://github.com/sergteje/Arquitectura/actions/runs/52267744750/artifacts/18039211865) 836537 bytes SHA256 `0ba23de99a4983c156a375290340437ce203ec7331053da7a77bf3ec862edd4b`, expiry2027-01-04T09:39:58Z. ZIP SHA/CRC27/XML/JSON/HTML/checkout/scope/projectRoot verificados. SDK11.0.101 y Stryker5.2.0, 104 casos únicos Pass (57/16/11/5/12/1/2), MTP104/1644,67.9406289s. Exactamente los cinco targets de #336; único cambio productivo desde el snapshot histórico: status blob `e83bee455bc2cce712989971f3d25ab21e0e6130` y los dos casos de regresión de #418 (blob `3d96ea7b81b904f45387566073a92d44c17e173a`), no cambios productivos en esta PR.

| Archivo | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DataTableDtos.cs | 10 | 0 | 0 | 0 | 1 | 5 |
| DataTableExportShapeRules.cs | 17 | 1 | 2 | 0 | 16 | 2 |
| ExportFilterPayload.cs | 14 | 0 | 0 | 0 | 4 | 3 |
| DataTableHandlers.cs | 64 | 1 | 1 | 0 | 18 | 8 |
| DataTableExportStatusHandlers.cs | 58 | 4 | 0 | 0 | 4 | 4 |
| Total | 163 | 6 | 3 | 0 | 43 | 22 |

**163/172 (94.77%)**, dos mutantes válidos adicionales detectados en el status handler; cambia el denominador, no una comparación de poblaciones idénticas. Los cuatro otros archivos mantienen exactamente los resultados V2. Los dos casos de formato no soportado o con espacio más filename null acreditan protección real: el reporte asocia ambos hashes de test `c4ca0180f6056be4fe0d35b5c3c99f498704cdba1375948e11e8e6cb1aee3acd` y `8eb59d6a7d0bee625a7fcd3cd86c3c12fa0e22e1891e4b858a3f40e899ac771d` en killedBy de #165 (inversión de guardia) y #158/#159 (operadores lógicos). Sin I/O real SQL/filesystem/host/servicios ni alteración de dependencias.

Las nueve mutaciones pendientes se conservan: Status #164/#183/#208/#216 comparaciones UTC al tick exacto sin reloj determinista; Create #310 fallback deserializador tras guardia Array, #257 NC respuesta null de un éxito fuera de contrato; Shape #514 catch con resultado out null, #497/#510 NC fallbacks no-array protegidos por IsFilterArray. Mismas limitaciones del snapshot histórico, IDs de esta nueva ejecución; CE/I excluidos sólo según reporte. No score global ni eliminación artificial del denominador.

El snapshot aceptado pre-fix permanece íntegro; se añade un registro distinto con el mismo scope y nuevo proofCommit. La contabilización sigue 67/313 (52 medidos +15 revisados cero), no sumar de nuevo los cinco archivos. El proof parte de #418 aceptada y su diff contra master contiene sólo las tres rutas de tooling y workflow temporal; todo producto/test/helpers/proyectos/props/SDK/auditoría idéntico. Retiro forward-only `5ec2d53ba334a62f981fa1079b5d055f92fa41e3`, trigger temporal retirado, sin runs nuevos. El workflow canónico conserva dispatch manual desde master.

### Revalidación MUT-04d tras reloj determinista #443 y actualización ResulTus #460

[Run 52429653626](https://github.com/sergteje/Arquitectura/actions/runs/52429653626) exacto `0b52637155695cbe704104f3161fe745ab546ba9`, tree `8eb379cebf977d5c3d33163dc7a8edc99a1a6fd7`, parent master `7a3336940875990f846332b2c394b39f7c8e01be`, job162185659336, [ZIP18105509040](https://github.com/sergteje/Arquitectura/actions/runs/52429653626/artifacts/18105509040) 897789 bytes SHA256 `f30ac09b7b2e770d36953b99c7ab4f6426405fd1ee4b7a52f195fb063df8552c`, expiry2027-01-05T02:04:03Z. ZIP SHA/CRC28/XML/JSON/HTML/checkout/scope/projectRoot verificados. SDK11.0.101 y Stryker5.2.0, 116 casos únicos Pass (57/16/11/5/12/1/2/12), MTP116/1748,105.3583449s. Mismos cinco targets; cuatro blobs y resultados anteriores idénticos, status `a31184006b4d2cb4dfc2e29a1401672d9d4ff4d1` ahora usa TimeProvider. Los constructores de tests y paquetes cambiaron por trabajos anteriores, por lo que se repitió realmente el shard completo.

| Archivo | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DataTableDtos.cs | 10 | 0 | 0 | 0 | 1 | 5 |
| DataTableExportShapeRules.cs | 17 | 1 | 2 | 0 | 16 | 2 |
| ExportFilterPayload.cs | 14 | 0 | 0 | 0 | 4 | 3 |
| DataTableHandlers.cs | 64 | 1 | 1 | 0 | 18 | 8 |
| DataTableExportStatusHandlers.cs | 62 | 0 | 0 | 0 | 4 | 4 |
| Total | 167 | 2 | 3 | 0 | 43 | 22 |

**167/172 (97.09%)**, frente a 163/172 tras #418: cuatro K adicionales y mismo número de mutantes válidos. Los cuatro mutantes anteriores de igualdad UTC #164/#183/#208/#216 constan Killed; `killedBy` contiene hashes `ce2d93f725c4610b467cbd6b72613bc6f7a8299609e0a0af7a024b0f2a91d115` y `766dcab625e94dd0172332e80dcb047addcd9e28efb4b7db4cc7ca641868bfa8`, ambos `ExportExpiryClockTests.StatusAndDownloadPreserveLegacyInclusiveAndScopedStrictExpiry` (el reporte no distingue los argumentos de las filas de teoría). Ocho casos de null/igualdad/ticks y cuatro tras lookup asíncrono, reloj oficial FakeTimeProvider, repositorios estrictos y MemoryStream. El Fact del mediador/host se conserva con cuerpo idéntico en clase independiente y no se selecciona para mutación. Build ordinario [52429653512](https://github.com/sergteje/Arquitectura/actions/runs/52429653512) en ese mismo commit: XML ZIP18107365342 SHA256 `4727df39831a31f35a66372cf4534825b15ae01784b9cf3530837737bf0a3952`, CRC y 1771 casos verificados (1716 Pass, 55 skips condicionados); los 13 casos originales de reloj Pass, incluidos los 12 puros y el host excluido del selector. No se elimina ni duplica ningún caso.

Quedan cinco mutaciones en denominador: Create #310 fallback de deserializador tras guardia Array, #257 NC respuesta null de un éxito fuera de contrato; Shape #514 catch con resultado out null, #497/#510 NC fallbacks no-array protegidos por IsFilterArray. CE43/I22 excluidos sólo según reporte. Sin producto, dependencias, SQL, filesystem, host o servicios reales en prueba aislada; excepción auditada sólo de herramienta y pin original intactos.

Snapshot nuevo del mismo scope, no reemplaza los dos registros históricos pre/post-fix ni añade archivos al inventario. Retiro forward-only `60e7f068729c4e45e2e9bc0ad56d1d9f11e424f9` con triggers de prueba retirados, sin runs nuevos. La integración canónica conserva el dispatch manual y los cinco targets, y exige incorporar primero el split de tests exacto antes del tooling/snapshot. No afirmar score retrospectivo en revisiones distintas.

## Evidencia MUT-04e DataTable — validadores de contrato y consulta/servicio scoped (#337)

Dos pruebas independientes del mismo issue, cada una con proyecto core único, filtro MTP de FQNs exactos, JSON fijo, baseline XML separado y los guards de aislamiento y auditoría originales. Pin oficial Stryker 5.2.0 SHA256 `a5085504e781020f9f9096321c4d79aed586714bef4df7879526df90f07846b2`, SDK11.0.101 y runtime tool 10.0.16. Sin producto, dependencias, SQL/Redis, archivos, host, datos reales o servicios externos. La clase mixta de exportación con I/O no se selecciona; sólo se incluye su helper de fixture local para provenance. Los tests exactos de A/B se integraron primero (#429), tooling/snapshots después.

### A — validadores de shape

V1 [run 52286827227](https://github.com/sergteje/Arquitectura/actions/runs/52286827227), SHA `9bf158ec655c0b191916fd842940579a47eaafcf`, tree `8ee5315af2f09334a2580e0bb0abda7afe5751ee`, job161700261974, [ZIP18047066673](https://github.com/sergteje/Arquitectura/actions/runs/52286827227/artifacts/18047066673) 908750 bytes SHA256 `7ea2059769035b8c91991de7e5976dc34ab475929e8921e7f1126d8eb2b88568`, expiry2027-01-04T11:40:10Z. CRC26 entradas, XML198/198 únicos Pass, selección198/1644, 111.0462070s. Único target `DataTableValidators.cs`: 274K/37S/0NC/0T/17CE/43I = 274/311 (88.10%).

V2 final [run 52288081623](https://github.com/sergteje/Arquitectura/actions/runs/52288081623), SHA `3fd8639eeb3804e7fa104e1e1c046a27ba00a41b`, tree `e3d4effdab1b2ffacc9d5a086ea446a87f17121f`, job161704515840, [ZIP18046314444](https://github.com/sergteje/Arquitectura/actions/runs/52288081623/artifacts/18046314444) 920089 bytes SHA256 `0ed1ddb0eb27e8f5c76b5ab744f2a1a0cdfe763efe0e8ff23093fe0e37e3b631`, expiry2027-01-04T11:47:55Z. CRC27 entradas, XML208/208 únicos Pass (9/48/33/50/57/1/10 por clase), MTP208/1654, 85.1767152s. Ambos ZIP descargados y SHA/CRC/XML/JSON/HTML/checkout/scope verificados.

| Archivo | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DataTableValidators.cs | 309 | 2 | 0 | 0 | 17 | 43 |

**309/311 (99.36%)**, mismo denominador, +35 detectados. Diez tests de contrato público adicionales, originales 198 intactos: request nulo, formato y shape JSON, límites inclusivos de filtros/sorting/id/operator, nulls mezclados y claves inválidas, legado omitido/null/undefined, columnas/sorting nulos en preferencias y filtros/sorting/columnas de vista, agrupación opcional y límites, validación hija de create/update. Dos supervivientes #1050/#1057 líneas 142/147 cambian `&&` por `||`; TryReadFilterArray produce exclusivamente false/null en fallo o true/no-null en éxito en el camino alcanzable, por lo que conservan resultado observable. Incluidos en denominador, no pruebas artificiales de estados imposibles. No NC ni timeouts.

Config V2 blob `3609c40417fa67a1b85c7bd448fc65c468f2ac16`, runner `c6dbbd405381f413a473dfed5e0c7d648f0b3023`, VerifyPilot `9329396730f33113a3d3fedc9c0a04de864d01b8`, workflow temporal `6018efa3857495d8fa93bed8ce822c23379173ea`. Ramas preservadas, retiros forward V1 `480fa48a98ed3fbbd29e5a4bd709a5a3295e5787`, V2 `a352d6d68a88d6ea07341de479135f9b79b940e1`.

### B — reglas de consulta y servicio scoped

V1 [run 52286781793](https://github.com/sergteje/Arquitectura/actions/runs/52286781793), SHA `8cf90c53feb7f19de675260f4000c1301083d3c5`, tree `a3f67302e75a1e5624230fa6296427df7f1ed076`, job161700108092, [ZIP18046273344](https://github.com/sergteje/Arquitectura/actions/runs/52286781793/artifacts/18046273344) 773668 bytes SHA256 `1be3407b2f43405a7dc4cfd6603704d4093a7dba2fd2a442cb15291a151d8bce`, expiry2027-01-04T11:38:30Z. CRC22 entradas, XML42/42 únicos Pass (26+16), selección42/1644,54.9196958s; 84K/23S/4NC/0T/3CE/8I = 84/111 (75.68%). Por fichero (K/S/NC/T/CE/I): QueryRules42/7/4/0/2/6; Service42/16/0/0/1/2.

V2 inicial [run 52287556249](https://github.com/sergteje/Arquitectura/actions/runs/52287556249), SHA `d845f77b8eddc0675c660239f4f3ff8e6b15a096`, falló compilación por namespace y aserción del Error directo; no score. Fix forward únicamente en aserciones de test sin cambiar casos ni guards.

V2 final [run 52287808651](https://github.com/sergteje/Arquitectura/actions/runs/52287808651), SHA `deba652de4ce941d681680f15c6cdbad3f5bba09`, tree `58dadfc6c44b4224c8c47e3f83909c7e3369adb0`, job161703595908, [ZIP18046668007](https://github.com/sergteje/Arquitectura/actions/runs/52287808651/artifacts/18046668007) 783173 bytes SHA256 `0c83ad24d054f9451287c8fab9aab2869b5b67459107d06e7a61955999e8976f`, expiry2027-01-04T11:45:16Z. Ambos ZIP descargados y SHA/CRC/XML/JSON/HTML/checkout/scope verificados, XML55/55 únicos Pass (39+16), MTP55/1657,55.4369037s.

| Archivo | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| LabRequestGridQueryRules.cs | 51 | 0 | 2 | 0 | 2 | 6 |
| LabRequestGridService.cs | 58 | 0 | 0 | 0 | 1 | 2 |
| Total | 109 | 0 | 2 | 0 | 3 | 8 |

**109/111 (98.20%)**, +25 detectados, sin supervivientes ni timeouts. Trece casos públicos adicionales (7 Facts + 6 InlineData primitivos, originales 42 intactos): actor/org cero y negativos, proyección mixta visible/oculta, filtros Subject sin mutar identidad, arrays de strings BIGINT adyacentes válidos y mezcla inválida, error concreto Id y precedencia de shape sobre identidad; mock estricto de save inicial con revisión 0, schema/revisión inválidos y respuesta corrupta; límites nombre100/descripción500, configuración nula, vistas persistidas con filtros planos/anidados canónicos o inválidos y JSON con entrada null. No fallback global ni I/O real.

NC #1533 línea32 y #1548 línea43 cambian literal de atribución del error Id en las guardas defensivas posteriores a validación. El seed real `Arquitectura.Database/dbo/Seed/DataTable_Metadata_Seed.sql` permite sólo equals/in para Id; DataTableQueryRules.ValidateFilters rechaza valor ausente/null para ellos y operadores distintos antes de ValidateIdentity. DataTableViewRules aplica esa misma validación previa en la ruta de vistas. No se simula una definición ajena ni se invoca helper privado para subir score; estos dos NC siguen en el denominador, no se califican como muertos. CompileError/ignored excluidos sólo según reporte.

Config V2 blob `f5d6fca456d4c7da189189ad8e5f7790d5300369`, runner `c955d5a537ec43dfa119e6d28d933b550eb66a89`, VerifyPilot `32dcadd60dfe748d51f447b7eb6b8a0464ebad73`, workflow temporal `ade46ee4eee27009a73151b56cdaf16e5ccb87f5`. Ramas preservadas, retiros forward V1 `07758195c525485406b96ba63695831b9a7c2fb1`, V2 `7c44b4200fd855305f8d544e3fd4648536cb59f9`, sin runs nuevos por retiro B.

### Paridad e inventario

Master tests-only `afd7b232638a4dc385ffec2c666d1d9fd35833c4` (#429). Diff exacto frente al proof A: sólo su configuración, runner, verifier, workflow temporal y cambios de test del shard B no seleccionado. Frente al proof B: sólo su configuración, runner, verifier, workflow temporal y nuevo test del shard A no seleccionado. Todos los demás archivos idénticos, incluidos targets, tests seleccionados/helpers, proyecto core/test, global.json, props y metadatos de auditoría. `baselines.json` conserva los 21 snapshots previos y añade dos snapshots distintos; no reescribir los históricos porque una clase seleccionada crezca.

Se añaden tres rutas únicas al ledger (70/313 inventariadas: 55 medidas, 15 revisadas sin mutantes generados); no se inventa score global, ni se contabilizan de nuevo los tests, archivos fuera del scope o infraestructura/SQL. Ramas de proof preservadas sin disparadores temporales en master; workflow canónico exclusivamente dispatch manual desde master con dos nuevas opciones cerradas, guardrails, auditoría y pin sin cambios. Las declaraciones y límites de infraestructura no mutados o no revisados mantienen su estado pendiente del inventario.


## MUT-05a — Caché de consultas (#431)

Shard fijo `query-caching`, único target `BuildingBlocks/BuildingBlocks.Abstractions/Caching/QueryCachingExtensions.cs` (blob `0e3046796fd31c8c23c4287f046f2f2c5d1a9902`). Selección exacta de dos clases: `Arquitectura.Tests.Caching.QueryCachingExtensionsTests` (6→9) y `Arquitectura.Tests.Modules.WeatherForecastHandlerTests` (15). Diccionario in-process, mocks estrictos y consumidores Weather, sin Redis/SQL/filesystem/host/servicios reales.

- V1 [run 52297961936](https://github.com/sergteje/Arquitectura/actions/runs/52297961936), SHA `dbac76a8b2b312ca51285070bc4c9f3c8368e32f`, tree `80ca29bfd434b750a4949295c5f3f6cb4d8e8aa0`, job161737394154, [ZIP18052185187](https://github.com/sergteje/Arquitectura/actions/runs/52297961936/artifacts/18052185187) 718009 bytes SHA256 `5b180a6da031164eb312842f506d09738ec7646f772c34c1812d8cab7104ba31`, expiry2027-01-04T12:49:13Z. CRC22 entradas, XML21/21 únicos Pass (6+15), MTP21/1667,82.6626594s.
- V2 [run 52298845900](https://github.com/sergteje/Arquitectura/actions/runs/52298845900), SHA `c27050c9403d03e1537b20defb4701de3f727d31`, tree `58916dab808c07a77e832e3e95a4da925e6dd85f`, job161740354684, [ZIP18051192337](https://github.com/sergteje/Arquitectura/actions/runs/52298845900/artifacts/18051192337) 719449 bytes SHA256 `917890d8cd3563890f2d6a46cd5269a3560d80099486473f28410f5632f229ba`, expiry2027-01-04T12:54:09Z. CRC22 entradas, XML24/24 únicos Pass (9+15), MTP24/1670,52.4892587s.

Ambos ZIP completos descargados, verificados digest/tamaño/CRC/checkout/scope/XML/JSON/HTML. Conteos del único fichero:

| Proof | K | S | NC | T | CE | I | Score válido |
|---|---:|---:|---:|---:|---:|---:|---:|
| V1 | 7 | 3 | 0 | 0 | 0 | 2 | 7/10 (70%) |
| V2 | 10 | 0 | 0 | 0 | 0 | 2 | 10/10 (100%) |

Mismo denominador, +3 detectados: IDs2,3,4 (líneas37–39) suprimen `ArgumentNullException.ThrowIfNull(cache/query/factory)`; cada nuevo test público detecta su guard concreto con `ParamName` exacto, ausencia de llamadas al colaborador/factory. Son errores de programación, no excepciones para fallos esperados de negocio. Los 21 casos originales permanecen intactos. Ignorados #1/#10 por el filtro de bloques ya cubiertos, no incluidos en denominador.

**Limitación RPC:** ambos logs registran un timeout y reinicio del runner MTP al ejecutar el mutante #8 (línea52, invierte `cached is not null` a `cached is null`), consistente con el test de lector tardío esperando una factory que el mutante no ejecuta. JSON clasifica #8 Killed con siete `killedBy` independientes: hit/miss/fallo/fallo con cancelación directos y opt-in/hit, fallo no cacheado y página Weather. Esos casos contradicen directamente la inversión. Se conserva la clasificación real y el denominador, no se afirma ausencia de timeout de RPC por el contador final T=0.

Config V2 blob `c3a56fe09a752cb3e4e0e626739de28b7488986f`, runner `ea9ecf35f67c92b277d7cd13e200c08509d35e02`, verifier `4ecec2fc0ca7ec8766e0aaf36fb99586b98a6519`, workflow temporal `521c63407d0a9a1c1fd96db7401bf57cd7c81cc8`. Ramas preservadas, retiros forward V1 `864405f3c7421b3371401c2f0e47177bbed6fc4a` y V2 `a778d42e9c1c51aadf1bd00c2f64493d9102e9d3`; sin volver a activar el disparador temporal.

Paridad: tests-only #434 integrado en master `10fcfc06493bc5974962c9605d3b1c044ea5f027` con blob de test V2 `59905e8ec184f8a5bd6398af8c97275ed4c56fc5`; clase Weather `6b104fb008fd930c2289f4d3b96f4191b3fd4d38`. Contratos `IDistributedCacheService.cs` `315afe785316e7dd62289c02edb4088edeb2dac8`, `PipelineMarkers.cs` `af265d93e8e8afa74e5a96e306e1c14f02f10600`; consumidor `WeatherQueries.cs` `db9109b584d8e325c6d1a1a4d51123160dabace9`, `WeatherForecastHandlers.cs` `5825c8ea9c112dedb13d8ec9f825cdca5a6fea5c`. Proyectos Abstractions `8636604646c2e32bb21a61539a521f6eb64092c1`, Weather `32a74bd67773e8b4907eb7d7b3ec51cecde85671`, tests `1f2a57b4a630bd4850b65874fe21b499e2566707`; `global.json` `27d26fcbe13eae923e45537101b7f5edc0c553c7`, props `0b1c523633706e7ada0fcec9ea3029b1a534922a` / `0ccaefb43bac5279fd8f8ad7ea37585327bba636`, auditoría reporter `9dbf05273043d1079275605a38060d27437c2416`. No cambio de proyecto ni dependencias. Se conservan 23 snapshots previos y se añade uno nuevo; 71/313 rutas (56 medidas, 15 revisadas sin mutantes generados), 242 pendientes. El workflow canónico mantiene exclusivamente dispatch manual desde master, una nueva opción allowlisted, mismos pin/guardrails/auditoría, sin rerun retrospectivo ni score global.

## MUT-05b — Servicio privado de Documents (#432)

Scope fijo `documents-service`, proyecto `Modules.Documents`, único target `Features/DocumentService.cs` (blob `b890271a25fa5ca14038025ce83e72ee8d6766d5`). Clase exacta `Arquitectura.Tests.Documents.DocumentServiceTests` (10→12), dobles estrictos de permisos, repositorio y storage, stream en memoria, actor local. Sin SQL, filesystem, host, servicios externos ni cambios productivos. Los helpers de prueba son internos a la clase; `DocumentFilePolicy` y `DocumentRecord.ToDto` son contratos/colaboradores, no targets de esta prueba.

- V1 [run 52298092069](https://github.com/sergteje/Arquitectura/actions/runs/52298092069), SHA `5dcfd43c6460631cbf803a655a1e1664714d364b`, tree `5169adffc4a30f6a280700d3a25e71a5c1dc20d5`, job161737832287, [ZIP18052165605](https://github.com/sergteje/Arquitectura/actions/runs/52298092069/artifacts/18052165605) 709945 bytes SHA256 `b4224c284f6620c33b5514a440871f6721153222345290f0d703bd3b7d7431e6`, expiry2027-01-04T12:48:52Z. CRC21 entradas, XML10/10 Pass, MTP10/1667,32.8876419s.
- V2 [run 52298838527](https://github.com/sergteje/Arquitectura/actions/runs/52298838527), SHA `6abfe04676803eb503d764aeb4c511ef7e591bc0`, tree `c0ba29e8789b57383f5b5839e3eff6ad7fe4aee9`, job161740331147, [ZIP18049804127](https://github.com/sergteje/Arquitectura/actions/runs/52298838527/artifacts/18049804127) 711325 bytes SHA256 `70cfbecb719c85a4e6c6b1fac43583cc9f2f1199cfc5f91161fec6ff4a336dac`, expiry2027-01-04T12:54:13Z. CRC21 entradas, XML12/12 Pass, MTP12/1669,57.6027795s.

ZIPs completos descargados; digest/tamaño/CRC/checkout/scope/XML/JSON/HTML y aislamiento verificados.

| Proof | K | S | NC | T | CE | I | Score válido |
|---|---:|---:|---:|---:|---:|---:|---:|
| V1 | 11 | 6 | 0 | 0 | 6 | 3 | 11/17 (64,71%) |
| V2 | 16 | 1 | 0 | 0 | 6 | 3 | 16/17 (94,12%) |

Se detectan cinco mutantes con dos Facts nuevos y aserciones reforzadas en la teoría existente: IDs4/6 (línea18, límites de longitud declarada cero y máximo inclusivo), IDs11/12/13 (línea37, distinguir código de cuota agotada de documento no disponible). Se conserva la ausencia de llamadas/no consumo del stream en casos rechazados y los diez casos originales. No se asigna un buffer de 10 MiB ni se abre storage real.

**Limitación real:** #9 (línea32) elimina la planificación del plazo de dos minutos (`deadline.CancelAfter`). Es un cambio de comportamiento, no equivalencia observable demostrada; la prueba aislada no observa ese plazo determinísticamente. Se conserva en denominador sin espera artificial ni seam productivo para el reloj. Los seis CE y tres I excluidos corresponden únicamente a categorías reportadas por Stryker. Los otros siete archivos del JSON sin mutantes estaban fuera del scope y no se contabilizan.

Config V1/V2 blob `7507b6f4e4ef0119e9415398c9ce4fb3171e37ec`, runner `eb920793cec1737ab6946da88aa6db6ac5e3cf35`; verifier V1 `a8885d68886390e1913bdf68165e5dd5ecd9bcfc`, V2 `0d91979a76f5977e79a13c5be38fe7b4f34d09aa`; workflows temporales V1 `bda07fe8e3b2c64a8430f74c9369e888081f41d6`, V2 `9388e27217c5db230d0439a6a4708855161af956`. Ramas preservadas, retiros forward V1 `3c406eaedb7dfe79d93d09201385dd6213f448dc`, V2 `80f05ab1114439ae855f1ad5774055490e9daf61`, sin runs nuevos por retiro.

## MUT-05c — Servicio de trabajos PDF (#433)

Scope fijo independiente `pdf-report-jobs`, mismo core, targets explícitos `Features/PdfReportJobService.cs` (blob `676ee436c6155b845300b34362ee2fef5807a9b5`) y `Errors/PdfReportJobErrors.cs` (blob `1cef5064d9d87e4cd555d400fe3aa1ca0844978e`). Clase exacta `Arquitectura.Tests.Documents.PdfReportJobServiceTests` (7→8), dobles de actor/permisos/repo, sin renderer, worker, cola, SQL, filesystem, host o servicios reales.

- V1 [run 52297951349](https://github.com/sergteje/Arquitectura/actions/runs/52297951349), SHA `0c9acc04d9b15751a074c04b5d50ac57bb4e4ab2`, tree `2c4f876bd1b2922d5c6845b9023a17fec9b2d8ec`, job161737357729, [ZIP18051087155](https://github.com/sergteje/Arquitectura/actions/runs/52297951349/artifacts/18051087155) 707847 bytes SHA256 `8d03534f860b9bdd489e85c70ab30829e3286bdd2220f0c2dc0b00cc50264568`, expiry2027-01-04T12:48:12Z. CRC21 entradas, XML7/7 Pass, MTP7/1667,38.4279561s.
- V2 [run 52298689313](https://github.com/sergteje/Arquitectura/actions/runs/52298689313), SHA `f65f2614ed3cb421901d1d6c24b44b1b1c343ac5`, tree `233e4042255fdab8b30c58226281b0262f4caecc`, job161739833783, [ZIP18049949172](https://github.com/sergteje/Arquitectura/actions/runs/52298689313/artifacts/18049949172) 708631 bytes SHA256 `9d35d2966399cb12e94318a513cda28708ad2403bdc11262f7c2ae05251b78d6`, expiry2027-01-04T12:53:03Z. CRC21 entradas, XML8/8 Pass, MTP8/1668,48.1325938s.

ZIPs completos descargados; digest/tamaño/CRC/checkout/scope/XML/JSON/HTML y aislamiento verificados. Desglose:

| Proof / archivo | K | S | NC | T | CE | I | Score válido |
|---|---:|---:|---:|---:|---:|---:|---:|
| V1 / servicio | 10 | 2 | 0 | 0 | 8 | 0 | 10/12 (83,33%) |
| V2 / servicio | 12 | 0 | 0 | 0 | 8 | 0 | 12/12 (100%) |
| V1/V2 / errores | 0 | 0 | 0 | 0 | 0 | 0 | Sin denominador |

Un Fact nuevo verifica cancelación ya pedida antes de validación (incluso petición inválida), autorización y repo para crear/consultar/cancelar. Detecta las dos supresiones de guardia #27/#38 (líneas16/36), mantiene siete casos existentes. El archivo de errores fue un target explícito, cero generados y códigos públicos cubiertos por el contrato existente: revisado sin score, no mutado. Los restantes archivos excluidos sin mutantes no se contabilizan.

Config V2 blob `86881e390e8d20df66576cded77326f3e36fa82e`, runner `fd046eeba0cbd9c6b6f8c86761eb4ba5715a27a7`, verifier `0416fdc56651d5ed4c81704effb146617f1b57c7`, workflow temporal `b50c899e41dea53573d8b46be4e1695f018d7150`. Ramas preservadas: retiro forward V1 `9c1dbe634f22380492dff9959e47df95472bd086`, V2 `3b65306833d71bea8bfa5ff5696aa93ea941c603`.

### Paridad e inventario de ambos shards

Tests-only #436 integrado en master `3904dd947bc56dd7a33be824603978cd8ec664db`, árbol `d61a27b981e54b649de7ec7e219e1a2795576864`. Los blobs de test exactos son DocumentServiceTests V1 `8f3e53de593aa75f38f816fd6b87fe22b04557c9`, V2 `fcab88fdf47890c6412786d361a508bceff4a722`; PdfReportJobServiceTests V1 `1014623803ad75736cb98afa5b170aa3ca046a47`, V2 `3dc869b469cadcdf05679f4af24bf7d6f9f0de58`. La única referencia de proyecto de tests añadida (blob `c1119d1d39974ccd3245a647860c9508142a2e14`) apunta al mismo core existente transitivamente desde Api/Infrastructure. NuGet locked restore sin drift; ninguna referencia o dependencia de aplicación nueva.

Igualdad de subárboles exacta frente a ambos proofs: Modules/Documents `b3af5a5ba75799f6d6e0de6a581efeaf43f01156`, BuildingBlocks/BuildingBlocks.Abstractions `303c10e2deef1cf05b37152084f26afde008e8ee`; incluye targets, contratos/errores, repositorios e interfaces de identidad/storage, proyectos core/API/infra. Core project blob `3ffe82f3a9012fedf575dd19d0c2d3a1e8d840d6`, SDK global `27d26fcbe13eae923e45537101b7f5edc0c553c7`, build props `0b1c523633706e7ada0fcec9ea3029b1a534922a`, packages props `0ccaefb43bac5279fd8f8ad7ea37585327bba636`, auditoría reporter `9dbf05273043d1079275605a38060d27437c2416`. Test seleccionado y proyecto test coinciden exactamente en cada prueba. Diff frente a cada proof: caché de consultas aceptada (test no seleccionado, tooling/ledger), test del otro shard no seleccionado y tooling temporal/aislamiento del proof; no se atribuye a master una nueva ejecución mutante.

Se añaden exactamente dos snapshots preservando los 24 anteriores, y tres rutas únicas al ledger (74/313 contabilizadas: 58 con mutantes válidos y 16 revisadas cero generados). El denominador de cada shard conserva sus categorías; no score global ni reclamación de mutación de storage/SQL/renderer/worker. Workflow exclusivamente manual desde master con dos nuevas opciones cerradas, runner/pin/auditoría/aislamiento intactos.


## MUT-07a — Clasificación de errores SQL (#439)

Scope fijo `sql-error-classification`, proyecto BuildingBlocks.Infrastructure, target `Persistence/SqlErrorClassification.cs` blob `448d50be58d4557c3bd2705d4bcb0a27c7f56086`, FQN `Arquitectura.Tests.Persistence.SqlErrorClassificationTests` (59→64). Números/excepciones sintéticos, guardias y fallback puro; no conexión SQL, provider, filesystem, host ni servicios reales.

- V1 [run 52317989707](https://github.com/sergteje/Arquitectura/actions/runs/52317989707), SHA `b2b0a486c425d890bf7a0b372cd7ea4ac2be9bee`, tree `0ced1caa430313ae320873186afb603c130ef481`, job161805144860, ZIP18059876010 770521 bytes SHA256 `264a3ae24809834f59a7bc43f338215b5da6211730e5560a96699c977d0a911a`, expiry2027-01-04T14:45:02Z. CRC21 entradas, XML59/59 Pass, MTP59/1673,42.7203530s.
- V2 [run 52318835285](https://github.com/sergteje/Arquitectura/actions/runs/52318835285), SHA `1d9b2afba417bffa0da008de40e0ddb3152dcd2c`, tree `ef0f5fb8a0f440016a4a4d2cfb25e3a16ccaac0e`, job161808036747, ZIP18059992914 773463 bytes SHA256 `1971aca04d2a26ee60d04637ef57df64890cd0af6590f6a622c1e8c2b544065a`, expiry2027-01-04T14:50:32Z. CRC21 entradas, XML64/64 Pass, MTP64/1678,65.2049360s.

Ambos verifican digest/CRC/checkout/scope/XML/JSON/HTML, **10K / 0S/NC/T / 2CE/2I = 10/10 reportados**, sin subida del score. Cinco Facts nuevos comprueban exactamente códigos permanentes y su case-sensitivity, argumentos null/ParamName y fallback perezoso que no filtra texto interno. **Limitación de atribución:** siete K estáticos en el JSON tienen `coveredBy=[]`; el log MTP informa cero mutantes estáticos en captura agregada y `killedBy` varía entre V1/V2. En V2, #1550/1552/1554 atribuidos sólo a un test Timeout no relacionado con las cadenas modificadas. Conservar resultado histórico de herramienta, no afirmar 100% semántico limpio ni atribuir esos kills a las cinco pruebas nuevas. CE/I excluidos sólo como reportados.

Config V2 `3f48e7f482af6aa24550df59d2d4252086bf12e4`, runner `7b3ccb3acc38f12dd4a8824ae578cafa4c8f7ebb`, verifier `5df1a57cbd08b0dcfbd94fbb6f360c6b02b4329e`, workflow temporal `6eff21de97c53064f6407ff3d3ffde1cca75b76d`. Retiros forward V1 `37a358b68a43900e1b0891197371975cfb74cfa8`, V2 `14f2e32b36172e6b578bc0b0362df63079138d2f`, ramas preservadas.

## MUT-05e — Entidad, especificaciones y paginación (#440)

Scope fijo `abstractions-domain`, proyecto BuildingBlocks.Abstractions, targets `Domain/Entity.cs` `8e7bf1da42c482aa07c81f1c02d6819e62cefb87`, `Specifications/Specification.cs` `73b3c90d3d3279def08de2418b6bf43bbf81b0e8`, `Pagination/Pagination.cs` `a531c37f39aaf148e25eec702cb453a24a8d1dc1`. FQNs de `Arquitectura.Tests.Domain`: EntityTests, AuditableEntityTests, SpecificationTests, PaginatedResultTests (4/3/5/4→6/3/6/7). Objetos/expresiones en memoria; no EF/SQL, versionado persistido, filesystem, host ni servicios.

- V1 [run 52318012779](https://github.com/sergteje/Arquitectura/actions/runs/52318012779), SHA `dafd5e5bd075d128ac30229b61edb399394b2e78`, tree `ada938219afb776219461c67d557753c75a5e8ef`, job161805222084, ZIP18059471852 723405 bytes SHA256 `831546f8b06b05cadb857c111532c63456a48de95fa9fad274cb28bc17fac198`, expiry2027-01-04T14:45:31Z. CRC, XML16/16 Pass, raw JSON/HTML; **falló verifier RuntimeError, no score aceptado**. Raw 13K/5S/13NC/0T/4CE/4I/1R.
- V2 inicial [run 52319235542](https://github.com/sergteje/Arquitectura/actions/runs/52319235542), SHA `76e5b85a810345c8fef892098404b8d33e4ae56f`, tree `424cb6d5e406ed35f39f03c291773577bebb28db`, job161809390383, ZIP18058214283 17910 bytes SHA256 `be6481488c4c83ac3ddd388df5e83f4300a814515cc05312212960c6a2c9b596`, expiry2027-01-04T14:51:34Z. Fallo compilación de test CS8602, sin mutación/score; fix forward reordena dos aserciones sin suprimir nulabilidad.
- V2b [run 52319894637](https://github.com/sergteje/Arquitectura/actions/runs/52319894637), SHA `a2a12fa04ac5666be199638e20f1d17dbcfb3106`, tree `2a041cb64347ceaf4f2e4e9e96976a8cef4ebcc8`, job161811656084, ZIP18060656399 729104 bytes SHA256 `bbf2e8ae4cb4c4dc76b5cd49e9a9131569866d2c2bb6a7eb1429dacdab653bad`, expiry2027-01-04T14:56:29Z. CRC24 entradas, XML22/22 Pass, MTP22/1679,51.5973215s. Digest/CRC/checkout/scope/XML/JSON/HTML exactos.

| Archivo V2b | K | S | NC | T | CE | I | RuntimeError | Válidos conservadores |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Entity.cs | 15 | 0 | 0 | 0 | 4 | 1 | 1 | 16 |
| Specification.cs | 1 | 3 | 0 | 0 | 0 | 3 | 0 | 4 |
| Pagination.cs | 12 | 0 | 0 | 0 | 0 | 0 | 0 | 12 |
| Total | 28 | 3 | 0 | 0 | 4 | 4 | 1 | 32 |

Seis Facts reales: igualdad misma instancia/null/no entidad, matriz de operadores, versión por contenido (null/mismatch/longitud), NoneSpecification, defaults/Skip largo, respuesta de página con datos/total parcial/vacío y página anterior. Conserva los 16 originales; pasa de 13 NC a cero. Tres supervivientes #163/165/167 cambian sólo nombre del ParameterExpression de x a vacío: semántica del predicado compilado equivalente, no contrato de nombre, mantener denominador sin aserciones artificiales. No se reclama traducción EF.

El mutante #85 de Entity línea57 columnas70–83 sustituye igualdad interna por desigualdad y recurre en sí mismo. El runner MTP reintenta dos veces y registra host crash; el verifier sólo acepta exactamente ese RuntimeError (id/archivo/ubicación/original/reemplazo/mutator/razón y log de dos intentos del mismo host, singleton), no cualquier crash y no cambia gates de otros scopes. **No se cuenta como Killed**: el score conservador 28/32 = 87,50% incluye RuntimeError como no detectado; herramienta imprime 90,32% excluyéndolo. Per-snapshot scoreDefinition en baselines.json, schemaVersion1/default histórico intactos. Si cambia fingerprint o aparece otro RuntimeError, fallo de verifier y revisión, no ampliar allowlist automáticamente.

Config V1/V2b `d8a19644d9e01f885fc4be63702b78ecc9657ced`, runner `4211170f2f32e53a1113d1236ddc2058a81c4e50`, verifier V1 `d440eb718992c2c39e9e20e925efc3ecca6951d9`, V2b `8aeb3d279f57c0bbb4719f51ed6bd4a66a74d0ae`, workflow temporal V1 `64bf5ea4329b7f4e46597cb18fe1c683a51491d1`, V2b `6f4d98ba62adbd5efd4ced97b6002bdd6c5c563f`. Retiros forward V1 `8a0eb2027cf32004504dadfdb4bea64dd8eef0d0`, V2 `e54dc9651beb55de0c65b45e53754058e8e5660e`, ramas preservadas.

### Paridad e inventario de #439/#440

Tests-only #441 integrado en master `7f13f5e39b6a94618a7f30c55cc7986d7e7e00b6`, tree `da6c0560a5062e53c76423ab313b13ab37187654`. Tres blobs exactos SqlErrorClassificationTests `d01988408ac884fd52622d138e4d720b38c5109f`, EntityTests `f20461da795dea28cf3848d6373be6c548c3d15b`, SpecificationTests `0f183f7852fc4c3cf0a06217d7e17f9393ca23f4`; proyecto test `c1119d1d39974ccd3245a647860c9508142a2e14` intacto, ninguna referencia/dependencia nueva. Subárboles BuildingBlocks.Abstractions `303c10e2deef1cf05b37152084f26afde008e8ee`, Infrastructure `a5de02da2abab7211075dd44436af506711dfb83`, AspNetCore `127df745938fcde081626673371ed308c52cb081` exactos frente a los proofs relevantes; SDK/props/reporter iguales. Diff sólo tooling/ledger histórico #437, test no seleccionado del otro shard y tooling temporal de prueba. Dos nuevos snapshots preservan los 26 anteriores; cuatro rutas únicas medidas (78/313: 62 medidas +16 revisadas cero generados), 235 restantes. Sin score global, sin rerun retrospectivo ni mutación real SQL.

## MUT-05d — Inbox y autorización de notificaciones (#438)

Scope fijo `organization-inbox`, proyecto Modules.Notifications, cuatro rutas explícitas: `Features/OrganizationInbox.cs`, `Features/OrganizationNotificationSubscriptionAccess.cs`, `Features/OrganizationInboxHandlers.cs` y `Contracts/NotificationScopeId.cs`. FQN único `Arquitectura.Tests.Modules.OrganizationInboxTests` (9→13). Dobles estrictos de repositorio/publicador y tiempo sintético; no SQL, SignalR, filesystem, host ni servicios reales. Los cinco casos existentes del consumidor puro ejercitan su contrato, pero no se muta infraestructura.

| Prueba | Baseline / selección | K | S | NC | T | CE | I | Score válido | Duración |
|---|---|---:|---:|---:|---:|---:|---:|---|---:|
| V1 | 9/9 de 1673 | 22 | 3 | 0 | 0 | 8 | 2 | 22/25 (88%) | 41.2387305 s |
| V2 | 13/13 de 1677 | 25 | 0 | 0 | 0 | 8 | 2 | 25/25 (100% de la muestra) | 72.4567341 s |

V1 [run 52317902509](https://github.com/sergteje/Arquitectura/actions/runs/52317902509), commit `276a6befba234c97706cddac6320c8b7cd081079`, job 161804837008, ZIP18058558551 (710394 bytes), SHA256 `047b6379559474119f7c08c0d5e7f7f37b2118278cfebe8146459f5d0acda817`. V2 [run 52318756373](https://github.com/sergteje/Arquitectura/actions/runs/52318756373), commit `1e77b4f2338636c8b9edd4a0dc82ad354c0b7c86`, job 161807766389, ZIP18060665793 (712876 bytes), SHA256 `8b12720ffed5a10d3d81ab048b8a7c88a0502c3f63d41fc928c3205d5a5a0bbf`. Ambos verificados CRC (21 entradas), checkout/scope, XML único por clase y Pass exactos, paridad de selección MTP, JSON/HTML y categorías por ruta.

Los 3 supervivientes reales V1 (#14 límite inferior 1, #16 límite superior 100 y #25 actor cero) quedan Killed en V2. La teoría de límites inclusivos añade dos casos con argumentos exactos al repositorio; el Fact de actor autenticado cero deniega lectura/marcado antes de consultar el repositorio. Un Fact adicional verifica propagación de Result, scope BIGINT, actor, CancellationToken y valor false legítimo por handlers, sin inventar mutantes. Los nueve casos originales permanecen. Per-file V2: Inbox 13K/8CE/2I; SubscriptionAccess 7K; ScopeId 5K; InboxHandlers **cero generados** revisado por contrato público, sin score atribuido. Sin supervivientes o NC/T; 8 CE y 2 I excluidos como reportados, no score general del backend.

Tests/ref #446 integrados primero en master `e4f64d8c7add92bcbd5f0f94094de1e8836bee88`. Paridad exacta frente V2 de 18 blobs: targets, contratos/errores/repositorio, consumidor, proyectos Notifications/core/infra, test seleccionado `83ebefa4f303cde5ff8cf8dbae16fdfffae0b52e`, proyecto test `77efc1d5745e409fe814fe59f166a13ea026f888`, SDK/props/reporter. Referencia directa test-only al core transitivamente presente, sin dependencia nueva o cambio productivo. Otros tests no seleccionados y tooling histórico cambiaron; no rerun retrospectivo. Se preservan los 28 snapshots anteriores, se añade uno y cuatro rutas únicas (82/313: 65 medidas +17 revisadas cero generados), 231 restantes. Workflow exclusivamente manual, guardia estricta 13 casos y opción cerrada; aislamiento, pin/auditoría y gates previos intactos.


## Revalidación Auth (#316 y #344) tras TIME-01 y actualización ResulTus

Mismos dos targets `auth-sessions` y cinco targets `auth-declarations`, sin mutar implementación JWT ni SQL. Base actual `7a3336940875990f846332b2c394b39f7c8e01be` (tree `2901c31c443300a233847a38e351ca6e3acc8b53`), prueba exacta `aa5916024bb57bb071e456c35299c95922c21bd8` (tree `9400ba6000ca1c4112720331a67a0ed03a460e01`), [run 52429690695](https://github.com/sergteje/Arquitectura/actions/runs/52429690695) dos jobs aislados, sin servicios compartidos. Se mantienen los FQN anteriores y se añade `Arquitectura.Tests.Modules.AuthClockTests` (5 casos; login/registro/refresh, DI, JWT real efímero); mocks/TestServer en memoria, no SQL/Redis/red externa. El cambio de reloj no se atribuye retrospectivamente a mutantes previos.

| Scope | Baseline / MTP | K | S | NC | T | CE | I | Score válido | Duración |
|---|---:|---:|---:|---:|---:|---:|---:|---|---:|
| auth-sessions | 33/33 de 1748 | 13 | 0 | 0 | 0 | 0 | 7 | 13/13 (100% de la muestra) | 58.8631719 s |
| auth-declarations | 27/27 de 1748 | 0 | 0 | 0 | 0 | 0 | 0 | sin mutantes, no score | 34.5199931 s |

Sessions job162185774238, ZIP18107400074 (776415B) SHA256 `9ffcbe7b4a7e50f11ab66e57e96c03b0a0e061d85662bcc7882f56b9c65d63da`, CRC27/27, expiry2027-01-05T02:03:17Z; declarations job162185774681, ZIP18105664416 (767780B) SHA256 `ef3026353149df4b06e51200b350132463a2dc60882852133582be3fdf94f8fb`, CRC26/26, expiry2027-01-05T02:02:36Z. Ambos exactos checkout/scope/XML Pass/JSON/HTML, selección MTP y fuentes raw cotejadas con blobs Git.

Los 13 K se distribuyen en AuthHandlers 11K/6I (blob `d20c4d3baa1bcc62170e16338d1fbaea53e1f55b`) y OwnSessionHandlers 2K/1I (blob `a853267462043a92ba7284130ccf12596aff40be`); los `killedBy` de #18/#22, #24/#26/#27 y #29 incluyen respectivamente los nuevos tests de login/registro/refresh con el reloj. No atribuir el resultado a JWT infraestructura. En declaraciones, las cinco arrays de mutantes están vacías, incluido `IJwtTokenService.cs` (blob `04d406e9277d6c16de26ecd05e92325ba5bbbb6a`) con IssuedAccessToken/IssueAccessToken; tampoco se inventa un score para las cinco rutas. Original #316 12/12 y #344 cero preservados en snapshots históricos; la evidencia de las siete filas existentes se actualiza sin sumar rutas ni combinar scores.

Graph actual: test project `ba9999af2749855c6237af5fecc3d4cbc54926eb`, CPM `293ab14a526a7d76969fbbd0e391cd894a4b621e`, lock net11.0 `d655beea2fca4d505b9e31f02ff06c7cc550860c` (173 entradas); las pruebas históricas no tenían lock de tests. FakeTimeProvider11.1.0; ResulTus Analyzers1.9.1→1.10.0, Contracts1.2.0→1.3.1, Contracts.Mediator1.1.1→1.2.1, Mapper/Mapper.SourceGenerators1.3.0→1.4.0, Testing1.10.1→1.11.0, Workflow0.4.0→0.5.0. Testcontainers CPM condicionado a su piloto aislado, ausente de este grafo normal. Restauración auditada real y hashes de todo el archivo fuente (incluido lock) sin drift, tool pin/auditoría/aislamiento MTP intactos; ninguna dependencia nueva introducida por la prueba.

Configs sessions `8bf1eb42827dd442c13dc755c4ceebc80f0f660d`, declarations `d7383a183081c37d38702973c78dd014a4173862`, runner `fc9bc67f5c9920f67a8a27d639514adc3571e32f`, verifier `5ef53f4f680d205e8bfce716153c8c70406c1bf6`, workflow temporal `73c910f7a7f923fcb8a25f5891e00f77dc84ff8b`. Branch de prueba retirada forward `9fc95f3e8f4d909ee1f4de7fc5c0efe82cbcced8` (tree `6d466d2b5af1a7a1c02c16cd32d888ef833198db`), sin ejecuciones de retiro. Ninguna PR/producción ni cambio de tests/producto en esta prueba. Manual-only al integrar, sin score agregado ni garantía de cobertura global.

## MUT-08a — Invalidación de caché y diagnóstico operativo (#456)

Scope fijo `cache-invalidation`, proyecto BuildingBlocks.Infrastructure, target `Behaviors/CacheInvalidationBehavior.cs` blob `8afa362222d4121595f3bb12878a4aacfde36b6f`; FQN único `Arquitectura.Tests.Caching.CacheInvalidationBehaviorTests` (2→3 Facts). Dobles estrictos de cache y peticiones sintéticas, sin SQL, Redis, HTTP, host, filesystem o dependencias nuevas. Las pruebas de registro/orden del pipeline generado quedan fuera de este scope de Handle.

- V1 [run 52352141522](https://github.com/sergteje/Arquitectura/actions/runs/52352141522), commit `25a17a5ccffc7ad99e24f9f05ace21c17f4dba26`, tree `de920caa846e4554a163708b29fc044b55055126`, job161922251801, ZIP18074601007 (753841 bytes) SHA256 `cb8c29f1dbec88efa056aec3a5121dbed5360dd7c9c2b86f41f093b3f86816c5`, CRC21/21, XML2/2 Pass, selección2/1688,65.1348612s. 0K/5S/0NC/0T/2CE/2I, 0/5 válidos.
- V2 [run 52352841052](https://github.com/sergteje/Arquitectura/actions/runs/52352841052), commit `8626e88bbadca5957387a4eff3ba8e8ff430ce0d`, tree `9893ab41b3213b9f7ebcfeb679449f4e2a145785`, job161924677080, ZIP18073767385 (20313 bytes) SHA256 `87e93e1d4983bcfdffad462b64a734bdb37529866cdf77472b84f11b391a5f68` según metadata. Compilación correcta, baseline 2 Pass/1 Fail: Castle no puede crear el proxy ILogger del parámetro genérico Write privado de la clase de test. **No se ejecutó mutación ni se computa score**.
- V3 [run 52353215898](https://github.com/sergteje/Arquitectura/actions/runs/52353215898), commit `6a94388ac6796856c91299bb251134916a68cf05`, tree `d4a76dcd8486bba113a960464c0f16713aa5d8e8`, job161925969189, ZIP18074991761 (754778 bytes) SHA256 `abe1fc476b951e444baebb6e2f1784d863f502bbc43191379de00d27c90fcde3`, CRC21/21, XML3/3 Pass, selección3/1689,44.7397627s. **5K/0S/0NC/0T/2CE/2I =5/5 válidos (100% de la muestra)**. V1/V3 digest, CRC, checkout, scope, XML/JSON/HTML exactos; raw V3 atribuye los cinco K (#4–8) sólo al Fact nuevo `InvalidationLogsFailureWithRetainedTtlAndSuccessForTheCorrectPrefixes`.

V1 los cinco mutantes válidos sólo cambiaban logs (negación del resultado, eliminación de eventos o plantilla vacía). Los dos casos previos ya verificaban no invalidar fallo/no-marker, y éxito con cancelación postcommit e invalidación de ambos prefijos pese al false de uno; NullLogger no verificaba señales operativas. V3 conserva esos dos casos y añade exactamente uno: Warning con CachePrefix weather y mensaje fallo/TTL, Information con CachePrefix lab y mensaje invalidado, dos eventos, mismo Result e interacciones cache exactas. Write público únicamente en la clase de test permite el proxy sin alterar la lógica. Las dos CE (cuerpo/matching inválidos) y dos I (bloques ya cubiertos) permanecen fuera del denominador sólo como reportadas. **No** se afirma que todos los comportamientos de invalidación estén mutados, ni que Redis real esté cubierto por esta prueba, ni se agrega score global.

Config V1/V3 `028a802205616141ad3e4fe642041a5b8f5adbea`, runner `0ac725c27dc30df36625aa862b0b35864660a7e0`, verifier V1 `7f27b711b055735392d5853542a1579dd4a3a798`, V2/V3 `933670b1fa60e4b6e268874274853d3e564bc836`; workflows temporales V1 `3b77aebeb82e019b98923f01780d067ddcec9823`, V2 `2bed5f5978db2b1e1c949061279847fbf6dbbc67`, V3 `095b4ea0cda6823fde5a4049d19a86488af084da`. Retiros forward V1 `0ec9a819e5626d5f91758844748684d2330a3bb2`, V2 `911f62cc5921108f9548471c04694d5a7431a114`, V3 `331270a3f4f7a3213e1ef71e555c33c3a3f0f1aa`, ramas preservadas. Test original blob `0292e0174c9e95a4135963527c05f8eab99c2b0a`, V3 `693e718303fc25813d5eb40e3b2a79b723e4fb42`; target/proyectos/contratos/locks preservados en proofs. Lock histórico de tests `1489d19cd39fc2a6e4300e60bab1989cdd7e4abd` (173 nodos net11), restore explícito locked mode y auditoría transitiva. El guard del runner incorpora los tres locks nativos al conjunto comparado y conserva hashes de todo el archive. SDK11.0.101 y herramienta firmada5.2.0 ya aprobada con límite temporal; no extiende excepciones ni añade dependencia. Manual only en master y opción cerrada; no ejecución automática. Las actualizaciones de dependencias posteriores no reemplazan el snapshot histórico ni prueban una nueva puntuación.

Con esta aceptación se preservan los 29 snapshots previos, se añade uno y una ruta única: 83/313 (66 medidas +17 revisadas cero generados), 230 restantes según inventario de partida. Histórico, no rerun retrospectivo.

Tests-only #472 integrado en master `e554cc5d0f9eb8efc885ef785f3241660dd12afc`, tree `2c9c9e96d1094c2ad421e0c7563eae1f4787defe`, head `6b75dcef4b7cf9552945872ea5440ee213a1fa00`. Target, test V3 exacto, contratos, proyectos y SDK coinciden con la prueba histórica; **no** coincide el grafo de paquetes posterior a #460. CPM `293ab14a526a7d76969fbbd0e391cd894a4b621e`; lock de tests `d655beea2fca4d505b9e31f02ff06c7cc550860c` (173 nodos), host `c4483feada989f18e7fa5c3b7c4e01be89f3effa`, AppHost `be8d5dfac92e22fc77397d9bcb364d805c38d979` y piloto `b0d2e1c0477ee5deb5b5143c90e7a49d6cce5249`. Analyzers1.10.0, Contracts1.3.1, Contracts.Mediator1.2.1, Mapper/SourceGenerators1.4.0, Testing1.11.0, Workflow0.5.0; Core1.9.0 intacto. Los cambios de adopción #461 no afectan los archivos seleccionados. La CI ordinaria de los tests integrados verifica el consumidor actual; no se atribuye al grafo nuevo el score de V3 ni se reescriben los snapshots previos.

## MUT-08b — Resiliencia de mediador, configuración y diagnóstico (#462)

Scope fijo `mediator-resilience`, proyecto BuildingBlocks.Infrastructure, tres targets: `Behaviors/MediatorResiliencePolicy.cs` blob `a2bd328fc105fa4b9fa1d8d70aad23598c381df4`, `Behaviors/ResilienceBehavior.cs` `833f27f4cc70f1251a13363b0b6894623d385800`, `DependencyInjection/MediatorResilienceServiceCollectionExtensions.cs` `2ae7c6451d1b36ecfd941bc2e4e4dfb4cabb143d`. FQN único `Arquitectura.Tests.Mediator.ResilienceBehaviorTests` (13→16). DI y delegates en memoria, tiempo de retry acotado y logger capturado, sin SQL/Redis/HTTP/host/filesystem/servicios ni dependencia nueva.

- V1 [run 52392040189](https://github.com/sergteje/Arquitectura/actions/runs/52392040189), commit `11261fa6e102b6a546df9183ec3b89cb4ee7c4a9`, tree `d1989aead2855e6c9c029aa813842809ae5e1e8c`, job162058782725, ZIP18091875075 (763884 bytes), SHA256 `78d2e005f6ac96b9db282271e14802a976a29a97bcfd296cc78be53f52d92e41`, CRC21/21, XML13/13 Pass, MTP13/1688,63.1096979s. 10K/16S/3NC/0T/3CE/6I =10/29 (34,48%).
- V2 [run 52392792879](https://github.com/sergteje/Arquitectura/actions/runs/52392792879), commit `2360e3a0c70e05d9704d662ce53d61afe455c2fb`, tree `dc91f77e52c277c84707ebb89178ef0df38644bd`, job162061335372, ZIP18091835625 (17910 bytes), SHA256 `d5e7ae91f84a90ddcd64cf4af38d1c5b7a0f68c5e0c675730eb2d74e5717d8fb` según metadata. Fallo compilación CS8602 en dos lecturas del mensaje de log; **sin baseline/mutación/score**. V3 extracción nullable-safe sin suprimir nulabilidad ni debilitar aserción.
- V3 [run 52393118239](https://github.com/sergteje/Arquitectura/actions/runs/52393118239), commit `7aa15f277365dfbecb83140edb15e6b2b323b48f`, tree `368e80d3e8bc11cbcd8ff1eaed423141240fba93`, job162062433917, ZIP18091925391 (768284 bytes), SHA256 `c845d320e5f342adcb98443271cc25b2787130f9f2455b48a8b1dc4a4ae7fbd1`, CRC21/21, XML16/16 Pass, MTP16/1691,81.3988194s. **24K/4S/1NC/0T/3CE/6I =24/29 (82,76%)**. V1/V3 digest/CRC/checkout/scope/XML/JSON/HTML exactos; mismo denominador.

| Archivo | V1 K/S/NC/T/CE/I | V3 K/S/NC/T/CE/I |
|---|---|---|
| MediatorResiliencePolicy.cs | 6/6/0/0/1/1 | 12/0/0/0/1/1 |
| ResilienceBehavior.cs | 4/7/1/0/2/3 | 9/2/1/0/2/3 |
| MediatorResilienceServiceCollectionExtensions.cs | 0/3/2/0/0/2 | 3/2/0/0/0/2 |

Tres Facts reales preservan los trece originales: guardias públicas (ArgumentNullException/ParamName), registro DI genérico keyed y fallback real con configuraciones distintas y log estructurado de retry (1/3ms, 2ms keyed, sin medir latencia arbitraria), agotamiento Warning/Error con nombre y código, y llamadas/Result intactos para permanente, no idempotente y éxito. Raw V3 atribuye los 14 nuevos K exclusivamente a Facts relevantes: #50–52 guardias política, #55–57 schedule y log, #63/65/66/69/73 diagnóstico agotado, #183/184/187 DI/identidad. Sin atribución estática o ajena observada.

Cuatro supervivientes en denominador: #68/#72 swap AND/OR equivalente en Result bien formado (TryGetError true iff error no null); #182/#186 redundancia de guardia services null verificada en código del paquete exacto ResulTus.Resilience.DependencyInjection1.1.0, `ResilienceServiceCollectionExtensions.cs` blob `50b5cfba46b7c31780a7375246bdd02229b41f28`, ambas overloads factory ThrowIfNull(services) con mismo ParamName. #74 (fallback Describe vacío) queda NC por invocación únicamente detrás de IsTransient; no fabricar Result inválido, ni reflexión/stack/source aserciones. Todos conservados en el denominador, CE/I excluidos sólo como reportados. No score global ni mutación real de SQL/transacciones/locks.

Config `24671bd809f217ab504ca4dfca1168b16e82adfd`, runner V1/V3 `6b8c388bf172debd8f207864f340cc234c4f17bd`, verifier V1 `56d393b3b5d7b4e0ecdda76d46af5af944e28e9a`, V2/V3 `86090c6ea0644d5a478c27fbb8705cb847b68445`; workflows temporales V1 `0e325151417448a80cb5397276bb468fe4ae499d`, V2 `0c43cefaa19aa4746bbaa8b9946854fcd406cdd3`, V3 `9001f4f9b16d08eac03db0436345859c13e85ea7`. Retiros forward V1 `2257190fe673017ef2dfa8db13dfc0c340e97f2b`, V2 `10918e6f724aed0eb9f94246312e58eed9572119`, V3 `014043589d8481dce3a04ca7128ed02b8eea7ab4`. Ramas preservadas. Test original `d88000003ad2114e92f2195ea3addfde0b64b2ed`, V3 `797895b51c107a1aa11c4d94cfcb3de2d1f82b17`; lock tests173 nodos `1489d19cd39fc2a6e4300e60bab1989cdd7e4abd`, restore locked y auditoría transitiva. Las actualizaciones de dependencias posteriores no reemplazan el snapshot histórico ni prueban una nueva puntuación. Tests-only #477 integrado en master `8a528d6fd98fc06e4f6eed73aa0e9896763fa9f5`, tree `70f46a3a85b5505eefceb60204e4f8c26d053749`, head `3fa36317e73ec4f06f507925d20361dfe4ce058e`; tres targets y test seleccionado exactos, tooling/reporter/pin de herramienta existente sin extensión del riesgo. El registro canónico suma selector cerrado a los existentes (incluido #456) y conserva workflow manual desde master.

Se preservan los 30 snapshots previos (incluido #456) y se añade uno con tres rutas medidas: 86/313 (69 medidas +17 revisadas cero generados), 227 restantes del inventario de partida. Histórico, no rerun retrospectivo.

El grafo posterior a #460, documentado en #456 supra, conserva targets/contratos de fuente y test seleccionado pero actualiza paquetes/locks; la prueba V3 de #462 sigue siendo histórica, no una medición en dicho grafo.

## Revalidación Weather (#328) tras TIME-01 y actualización ResulTus

[Run 52429883842](https://github.com/sergteje/Arquitectura/actions/runs/52429883842), SHA `3ddc6f76fd5163b2f30722aa540f56167bfbd671`, tree `7abea2ba796763db321c567f5196e246d53f9c60`, parent `7a3336940875990f846332b2c394b39f7c8e01be`, job162186405561, ZIP18106253276 771497 bytes SHA256 `9a95c71377d91484f64f8a8e0b54661610a53de3b79c55d5d4889c595c906ca3`, CRC25/25/JSON/HTML/XML/checkout/scope verificados. SDK11.0.101 y Stryker5.2.0; 33/33 Pass (12/15/5/1), MTP33/1748,69.8515043s. V1 52429731727 SHA `9bbf29075639fc6e14aff55e2ba78ec34513b97b` falló guard de parent en checkout shallow antes de tests/mutación, sin score; V2 corrigió guard mediante git cat-file -p HEAD sin cambiar producto o tests.

Mismos cuatro targets y resultados que prueba histórica 52191416394: Validator31K/4I, Version4K/1S, Handlers6K/1I, Mapper cero revisado sin score. **41K/1S/0NC/T/CE/5I = 41/42 (97.62%)**. Survivor #53 en WeatherVersion, sustitución de null coalescing por texto no hex/longitud inválida, equivalente observable pero retenido. Validator y dos tests cambiados por TIME-01 usan FakeTimeProvider con zona local +14 y fecha UTC de cambio de día; no se selecciona el caso host `WeatherClockGeneratedDispatchTests`. Retiro forward-only `28b8caebe79d8f5f6c707cd3b6494d232683eb0d`; histórico intacto, no sumar archivos o score global.

## Revalidación Workflow (#325) tras adopción observación #461

[Run 52429642371](https://github.com/sergteje/Arquitectura/actions/runs/52429642371), SHA `f083c78117dc9685acb813d13958851e7e253f97`, tree `650aa7978134c77f0b6c605bd49df826a122224c`, parent `7a3336940875990f846332b2c394b39f7c8e01be`, job162185625106, ZIP18104969022 794188 bytes SHA256 `1f2c6fe0a58a840c3110d3403ef836d782e1bc446e341c7b68bdeafbfe480a08`, CRC23/23, XML/JSON/HTML/checkout/scope verificados. 39/39 Pass de1748, clases 11/16/12, 42.1593006s. Exactos dos targets, Submission27K/7CE/1I y Transition56K/6CE/3I. **83K/0S/0NC/T/13CE/4I = 83/83**, mismo denominador y resultados que histórico 52138827429. Todas las mutaciones K con killedBy no vacío. 12 casos reales Ambient Activity ya integrados, dobles estrictos sin host/SQL/servicios. Restauración bloqueada en proof, canonical conserva el restore bloqueado general más estricto de Auth. Retiro forward-only `93b5734797b572bed1666fdef6d6bc5990a5dbc6`. No se añade archivo productivo al inventario ni se altera snapshot original.

## MUT-05 — Importación de solicitudes (#474)

Shard manual fijo `lab-request-import-core`: exactamente cinco rutas en el proyecto core, clase única `Arquitectura.Tests.Modules.LabRequestImportTests`; conserva 30 casos existentes y añade tres Facts directos. Sin nuevas dependencias, referencias, lógica productiva, SQL, filesystem real ni host; CSV/XLSX en memoria y dobles estrictos. No se muta el lector de infraestructura. Stryker 5.2.0 y runner/verificador/auditoría cerrados, identidad de ruta relativa exacta sólo para este shard (dos contratos distintos con el mismo basename), sin fallback ni cambios en claves históricas.

- V1: [run 52431410831](https://github.com/sergteje/Arquitectura/actions/runs/52431410831), commit `ec998a8ede2f062c36092e3b94c86bcaa058a9eb`, job162191570885, ZIP18107427323 777862 bytes SHA256 `772e51274e731d070575080ebef9d5304ae75c4f29f0ac7f0f6ef8c4032dfe3d`, CRC22/22, XML30/30 de1748, 40.0515055s. 10 K, 1 S, 6 NC, 0 T, 5 CE, 4 I; 10/17=58.82%.
- V2: [run 52432010108](https://github.com/sergteje/Arquitectura/actions/runs/52432010108), commit `76437ea93c0095b6ccddb3827e4ea3c6c7294b04`, job162193631014, ZIP18107617423 780087 bytes SHA256 `6c750b21ccae4f452baf38f2c80464510c02ce5df5726b0df1a07f3c75473ea8`, CRC22/22, XML33/33 de1751, 69.6874078s, JSON/HTML comprobados. 17 K, 0 S/NC/T, 5 CE, 4 I; 17/17=100% dentro del mismo denominador válido. No score global.
- Raw `killedBy` identifica únicamente `MixedImportRowsRetainErrorsRegardlessOfOrder` para #538 (Any→All), `PreviewValidatorRequiresPositiveOrganizationAndNonEmptyDocument` para #543–545 y `CommitValidatorRequiresPositiveOrganizationAndNonEmptyPreview` para #547–549. Casos válidos org1/Guid no vacío, inválidos org0/-1/Guid vacío con campo exacto; mezcla de filas en ambos órdenes.
- `Importing/LabRequestImportService.cs`: 7 K,5 CE,2 I; `Importing/LabRequestImportHandlers.cs`: 6 K,2 I; `Importing/LabRequestImportContracts.cs`: 4 K; `Importing/LabRequestImportErrors.cs` y `Contracts/LabRequestImportContracts.cs`: cero generados explícitos, sin score. CE/I excluidos sólo según reporte. Ambos triggers de prueba retirados forward, ramas preservadas. V1/V2 históricos sobre 7a333694; se integran primero las pruebas exactas, posteriormente tooling, sin afirmar ejecución retrospectiva.

## MUT-06 — Fronteras de seguridad HTTP, identidad y redacción (#475)

Base aceptada `7a3336940875990f846332b2c394b39f7c8e01be` (tree `2901c31c443300a233847a38e351ca6e3acc8b53`). Seis targets exactos, siete clases directas, proyecto Host ya referenciado desde tests. No WAF/arranque del host, SQL/Redis reales, filesystem, red externa ni credenciales reales; configuración se parsea sin conexión, streams y marcadores sintéticos en memoria. Nunca seleccionar las demás clases mixtas de JobsApiTests.cs.

- V1 [run 52431388782](https://github.com/sergteje/Arquitectura/actions/runs/52431388782), commit `7b4ea1b13eb304cf939848de1895b4312ea3303c`, tree `177bfaa084873e2b2f3f9c6f6d0a0fc8b238cf7f`, job162191494854, ZIP18106458189 872417B SHA256 `6e2185ff0cca6bc98b214b8715a108c26b82b71ff10ba5a656378cccbbbc53f3`, CRC26/26, expiry2027-01-05T02:15:50Z. Raw 75 Pass/MTP75 of1748,149K/58S/7NC/0T/8CE/20I,53.2685774s. **Sin score aceptado:** el verifier detectó dos nombres xUnit idénticos por truncación de distintos argumentos SQL largos. V2 conserva ambas entradas exactas y denegación, añade etiqueta corta diferenciada sin relajar unicidad.
- V2 [run 52432445358](https://github.com/sergteje/Arquitectura/actions/runs/52432445358), commit `0a424ba0aa9a9ec69bccbbc8bb49bb8bac86fdc8`, tree `b85906f0321a616d52fb31ec00f7411f0a2736d1`, job162195105262, ZIP18106374383 896594B SHA256 `f651a739b9b87ddc714d7ad4f9fbf1f6511eab2f4d11ad565f094a6a22056ee0`, CRC27/27, expiry2027-01-05T02:24:12Z. 100/100 XML únicos Pass, selección100/1773,67.7774857s; digest, checkout, scopes, fuentes, raw JSON/HTML y categorías verificados. Pin/auditoría/aislamiento y hashes del archivo completo intactos; ninguna dependencia nueva.

| Target V2 | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| CurrentUser.cs | 10 | 0 | 0 | 0 | 2 | 1 |
| ProductionDeploymentSettings.cs | 45 | 2 | 1 | 0 | 6 | 1 |
| ApiKeyMiddleware.cs | 63 | 2 | 0 | 0 | 0 | 5 |
| LogBodyRedactor.cs | 26 | 23 | 0 | 0 | 0 | 5 |
| RequestResponseLoggingMiddleware.cs | 30 | 2 | 0 | 0 | 0 | 6 |
| JobsApiAuthorizationFilter.cs | 10 | 0 | 0 | 0 | 0 | 2 |
| Total | 184 | 29 | 1 | 0 | 8 | 20 |

**184/214 = 85,98% de los mutantes válidos de esta muestra.** V2 +25 casos reales (75→100) y +35 K respecto del raw V1 no aceptado; mismo denominador raw. Los casos existentes permanecen y se refuerza el diagnóstico seguro de las configuraciones inválidas. Los nuevos tests detectan realmente claims fallback/precedencia (56/58/62/64), misma credencial (14/15), guardias SQL (32/33), credencial exclusiva jobs/marca/respuesta de denegación (416/417/427/433/442/446), autorización condicional de Documentos (462–464), corte exactamente1000/1001 después de enmascarar (650/653/654), petición GET/vacía (673/674/677/679) y buffering de stream no seekable (681); atribución por `killedBy` revisada.

**Limitación importante:** #601–623 son 23 supervivientes estáticos de nombres de alias de redacción con `coveredBy=[]`, incluso para alias ejercitados por pruebas reales existentes. No confundir la clasificación estática MTP con demostración de fuga o equivalencia ni añadir pruebas cosméticas para el score. Permanecen en denominador. Otros seis S: dos strings fallback JWT/API #8/#13 que aún quedan bajo umbral, dos mutaciones del diagnóstico de máquina #425/#426, dos del cronómetro/disposición de reader #686/#687; el fallback Redis #24 permanece NC. No se afirma equivalencia universal ni exclusión artificial. No score agregado, cobertura global, autenticación de producción ni mutación de criptografía/servicios.

Config `fb89a57e1922c76169d1debed09a1085285914bd`, runner `94697e663ad52675dc76235a4f8a34a31a782930`, verifier V1 `9c5e0bd4a74e28876e947f1c2be7d679aa0cc710` y V2 `1153aa3ba12d2dfdd6483e8a84e78bc3bbd0f37a`, workflows temporales V1 `97b6b411f419146e4ea9ba28d598af6ba248afce` y V2 `67886c6b2a423979fa66270ce4ffa4dc3100618a`. Retiros forward V1 `75143259303422511bab784d519a585b64293088`, V2 `aa55245c45585aac5eba40314734d0c4816bd033`; cero triggers de retiro, ramas preservadas. Seis test files exactos primero (sin producto), tooling manual-only después. Los seis targets son nuevos y medidos; no duplicar filas ni recalcular snapshots históricos.

## MUT — seguridad y adaptadores aislados (#506, #507, #508, #509)

Cuatro pruebas reales independientes, integradas como una sola revisión de tests + tooling manual para no dejar desalineadas las guardas exactas de clases reutilizadas. #506/#507 partieron de `62b2c4208674948195fcb73974ff916c32e34256`; #508/#509 de `a30c8b5bbc358b8bba7653cddb6578e06eb51841`. No se repite ni modifica un snapshot histórico; tampoco se afirma rerun de los cuatro shards sobre esta combinación posterior. Sin cambios productivos, de dependencias, gates de cobertura o ejecución automática por push.

### #506 — auth-infrastructure-issuance

- V final: [run 52506013217](https://github.com/sergteje/Arquitectura/actions/runs/52506013217), commit `0490902dd41a87b0dd5e089f867ab57b6bc158c5`, job162439718168, ZIP18138402758 794652B SHA256 `0b4008a5d8d74ecba34f3c6d4f56c3ba8a10fc84e1606c75c0abf27d94530e60`, CRC22/22, expiry2027-01-05T11:01:14Z. XML 26/26 únicos Pass; MTP 26/1811, 61.2833761s, raw 57/60 (95.00% de mutantes válidos de la muestra).

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| JwtTokenService.cs | 17 | 3 | 0 | 0 | 2 | 6 |
| JwtOptions.cs | 3 | 0 | 0 | 0 | 0 | 0 |
| AccountRecoveryOptions.cs | 15 | 0 | 0 | 0 | 0 | 0 |
| AuthModuleExtensions.cs | 22 | 0 | 0 | 0 | 0 | 1 |

- V1 run52503717252, SHA6b218958b87fe1b748553e5acc0fdd800df51381, job162431840833 ZIP18138170479 784621B SHA256 27aa7934e1096b04808a21e5a1a62edfc7cece9f81416d38e7eec96b5fd0a8b3 CRC21/21: raw 36K/23S/1NC/0T/2CE/7I, 13 selected/1798; no accepted result because post-mutation verifier MA0009 under the new analyzer policy. V2 same 13/1798, 36/60 after adding explicit one-second timeouts to two pre-existing regex calls, no gate suppression. V2 run52504552093 SHAbae5fda603532ef9467c7c924a0cf85d361ba75a job162434720732 ZIP18136884966 785518B SHA256 2d0562d17e1964736c991b459b16e94af836517be061b4f2882922e6b4ec36e8 CRC22/22,75.3114821s. V3 26/1811 and 57/60, same valid denominator.
- Three residual JwtTokenService mutants remain: #95 explicit Guid D vs default formatting observably equivalent; #104 ValidateIssuerSigningKey=false does not disable cryptographic signature checking; #108 First vs FirstOrDefault caught and mapped to same failure on missing email. Preserve denominator, no cosmetic tests. Relevant KilledBy verified, pure JWT signing/validation and composition in memory, no live host, SQL, mail or network.
- Exact test paths unchanged project graph; prior AuthClock class 5→15 expands future other scopes, not retrospective proof. Retired proof refs V1 423a4092ef0b81913850e90cd85dd653affa9e35, V2 816e85d0ff3013d5a920bd2276023e0c1ede8f46, V3 9973cc638f09dda0808b49d41cf48368ccf5ddde.

### #507 — datatable-access-policy

- V final: [run 52505000372](https://github.com/sergteje/Arquitectura/actions/runs/52505000372), commit `a7f54ab06cbb132a0d67d1325706e5dbd915aba6`, job162436237851, ZIP18137242928 834446B SHA256 `7b21b710c7971695b3941fa084eedb987dd2c33bda1665f8b1a7f24d3541e89a`, CRC22/22, expiry2027-01-05T10:54:22Z. XML 48/48 únicos Pass; MTP 48/1802, 48.4870339s, raw 51/51 (100.00% de mutantes válidos de la muestra).

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| GridAccessPolicy.cs | 13 | 0 | 0 | 0 | 1 | 0 |
| LabRequestGridAccess.cs | 38 | 0 | 0 | 0 | 1 | 1 |
| LabRequestGridErrors.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| ILabRequestGridRepository.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| DataTableRequests.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- V1 run52503672317 SHA9e52427fd174746e519137a544c88434efd1f05d job162431682867 artifact18136947148 830959B SHA256 57391ab567feb57ad90128316895fd954a01d5d7d9064c627d0cc01f8f64ac86 CRC21/21 raw33K/16S/2NC/0T/2CE/1I, 44/1798; not accepted verifier MA0009. V2 run52504326074 SHA49b982a4e8c59e45f1efd7a2b9a6a0b6afeb24cb job162433947040 ZIP18137867168 831822B SHA256 ba0e354388fa871f8c34951dd9454d11c1b12ab5bb01aca44dc01760f43f9980 CRC22/22,83.1746779s, exact44/1798 and33/51. V3 four new direct facts, 48/1802 and raw51/51. Three exact declarative targets zero generated, no score.
- Static MTP attribution caveat: #1472–1477 common column string mutations in LabRequestGridAccess are marked Killed with empty coveredBy and KilledBy GridAccessPolicyTests.SharedProjection_ExposesOnlyReviewedColumnsRegardlessOfCase, which is not the scoped-column test. Actual separate new LabRequestScopedGridTests.ScopedProjection_ExposesOnlyReviewedCommonColumnsAndAuthorizedNotes exercises all six scoped columns; do not infer correct per-test static attribution or a clean semantic 100%. #1468/#1469 notes-mask mutations have matching AccessDemand_NotesAndAllRowsAreIndependent plus unrelated shared projection attribution. Preserve raw classification and denominator.
- Pure scope/access masks, projections and metadata with mocked repositories and providers; no SQL/FS/host. Prior GridAccessPolicy 5→7, LabRequestScopedGrid 39→41 affect future manual selectors only; no retrospective claim. Retired proof refs462feea9b0ffd26a569b85e7c6771335bd884774,d5f14805133067defd243b7ea9483094e009496c,8db885a0752d074914e8d2bfa76916ade4b961ce.

### #508 — jobs-adapters-registration

- V final: [run 52505000171](https://github.com/sergteje/Arquitectura/actions/runs/52505000171), commit `25af3b257bbc0c4b8b085e6c54690ea7a4fe9c79`, job162436236640, ZIP18138566520 821471B SHA256 `e293fc268122105e4392b1ccd86ffed188bea257ff21116e56451f92eba1a516`, CRC21/21, expiry2027-01-05T10:55:09Z. XML 13/13 únicos Pass; MTP 13/1804, 74.8555118s, raw 20/23 (86.96% de mutantes válidos de la muestra).

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| BackgroundJobFilterProvider.cs | 6 | 2 | 0 | 0 | 0 | 3 |
| HangfireBackgroundJobQueue.cs | 2 | 0 | 0 | 0 | 0 | 1 |
| HangfireRecurringJobScheduler.cs | 3 | 1 | 0 | 0 | 0 | 1 |
| JobServiceCollectionExtensions.cs | 7 | 0 | 0 | 0 | 0 | 2 |
| UnavailableBackgroundJobQueue.cs | 1 | 0 | 0 | 0 | 0 | 0 |
| UnavailableRecurringJobScheduler.cs | 1 | 0 | 0 | 0 | 0 | 0 |

- V1 run52504322805 SHA64988642b4c2c477ae611918d130953c85fea934 job162433933968 ZIP18137742620 817076B SHA256 5dd521fe0daacc1a29ee515b781b32b8c1bdfd7cdd8e256ec899132ca25028d2 CRC21/21, exact7/1798 and9K/13S/1NC/0T/0CE/7I (9/23),49.7153050s. V2 six direct facts and strengthened no-config diagnostics, preserves originals, exact13/1804 and20/23 on unchanged valid denominator.
- Remaining #1343/#1348 toggling GetCustomAttribute inheritance are observably equivalent because the neutral attributes declare Inherited=false. #1404 local null method guard repeats downstream Hangfire null check with same ParamName methodCall before mocked manager. Retain all three in denominator. All 11 new kills specifically map to intended tests; MTP coveredBy contains all selected cases, not reliable fine-grained coverage. No semantic overclaim.
- Pure mocked Hangfire manager/client + in-memory DI, no actual storage, SQL, filesystem, host or network; unavailable exceptions are explicit exceptional configuration failures. Retired proof refs8b6d77189c542e2c18e08204da7336ea125b579b and e3d23a780e75bb6c8348dc30c914d195d739b05a.

### #509 — notification-transport-security

- V final: [run 52506480751](https://github.com/sergteje/Arquitectura/actions/runs/52506480751), commit `0c04f8a3abbb18bafdb313869e7bd21d62d547ac`, job162441241797, ZIP18139246017 779413B SHA256 `86314875104b8fe4d55dc81254b557f2e3533df35d2ab080c473b5d4a6cb5f16`, CRC21/21, expiry2027-01-05T11:04:06Z. XML 10/10 únicos Pass; MTP 10/1802, 64.3556135s, raw 37/37 (100.00% de mutantes válidos de la muestra).

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| OrganizationNotificationsHub.cs | 29 | 0 | 0 | 0 | 14 | 2 |
| HubNotificationWakePublisher.cs | 8 | 0 | 0 | 0 | 1 | 2 |

- V1 run52505775711 SHA5717bb3af54ce1cc3f4e3873e22c247dae119526 job162438896904 ZIP18137278724 776409B SHA256 4e9d51441366de6be345499471b2c1faa23a5397a645827c82ec066cc5466c4b CRC21/21, exact6/1798 and30K/6S/1NC/0T/15CE/4I (30/37),57.0225093s. V2 four direct security facts, strengthened denied Ok=false preserving old error codes; exact10/1802 and37/37, unchanged denominator.
- Actual KilledBy of all seven new kills matches intended security tests: #29 signed-sub precedence/zero actor, #31 signed fallback, #34 zero actor, #35 denied auth, #38 malformed organization, #40/#47 false grant. MTP coveredBy all10 caveat; direct relevant assertions verified. No coverage/score claim for other transport files.
- Only actual Hub and publisher methods, strict mocks, claims and in-memory groups/items. No HTTP, SignalR live transport, host, SQL, filesystem or network; excluded endpoints/transport middleware and already measured NotificationScopeId. Retired proof refs5f10ff7733293c2bae2560be3c73bb3708ff18e5 and d0e68e23e42f63ddd6791f28b3a7ae0f0e22ca4c.

### Compatibilidad de las guardas futuras con clases compartidas

El verificador histórico de scripts recibió dos timeouts explícitos de 1 s para los mismos patrones regex (MA0009); los errores siguen fallando cerrado. No cambia ninguna severidad. Las nuevas pruebas amplían AuthClockTests (5→15), GridAccessPolicyTests (5→7), LabRequestScopedGridTests (39→41). Por tanto sólo se ajustan las cuatro guardas estrictas ya existentes de conteo: auth-sessions 33→43, auth-declarations 27→37, datatable-export-contract 116→118, datatable-scoped-query-service 55→57. Las demás guardas y filtros permanecen iguales; otras selecciones que ya usaban esos FQN verán nuevos casos normalmente. Los 38 objetos `proofs` anteriores quedan literalmente intactos, con sus conteos, SHA y score reales. Las cuatro nuevas pruebas prueban sus propios objetivos de forma independiente, no revalidan retrospectivamente los anteriores. 114/313 contabilizados (92 medidos, 22 cero); no es porcentaje de cobertura ni score global.

### #510 — email-notification-rendering

- V2 [run 52508233473](https://github.com/sergteje/Arquitectura/actions/runs/52508233473), commit `8b7c55cfe503c1c9941348e88284d6d01d16510b`, job162447074271, ZIP18139600960 849441B SHA256 `521f93af95b45b13565928d145f27d8556420e10b34379710a1e271e001887b3`, CRC25/25, expiry2027-01-05T11:14:26Z. XML21/21 únicos Pass, MTP21/1810,58.2483663s, raw 105/117 =89,74%.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|---:|
| EmailTemplateRenderer.cs | 57 | 6 | 2 | 0 | 0 | 4 |
| EmailNotificationOptions.cs | 10 | 0 | 0 | 0 | 0 | 2 |
| FailureAlertDeduplicator.cs | 38 | 4 | 0 | 0 | 3 | 10 |
| FailureAlertEmail.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| JobLifecycleEmail.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- V1 run52507103160 SHAffd4741acc23f5b4a1521b3ec034a82498173e46 job162443300761 artifact18137433945 836468B SHA256 a455af131da43ec8a47ac2ab06c4808e7d781fe25c8854c9a522bf87a7fb6efd CRC24/24 duration83.2986736s, exact8/1798; 53K/36S/28NC/0T/3CE/16I =53/117. V2 one existing file with 12 new tests, strengthened fallback logger, selected one additional pre-existing pure mock class; exact21/1810 and105/117, same denominator. Five FQNs share this file; no earlier mutation scope selects any, no further historical count changes.
- Residual renderer #1433–37 five static regex/resource literals have empty coveredBy, no semantic equivalence proven; #1500 First vs FirstOrDefault same existing resources. NC #1496 unknown placeholder and #1501 missing resource not exercised by real templates. Redis #1548 zero impossible valid script result, #1550/1552 checked overflow only extreme/corrupted signed result, #1556 warning literal not asserted while actual warning/exception/fallback verified. All ten survivors and two NC remain valid denominator; no cosmetic score chasing.
- Actual KilledBy relevant to intended selected test behaviors; includes prune #1529/1533/1534/1537; strict mock #1541/1542/1544/1545/1546/1547/1549/1551/1553; fallback #1555. No actual Redis/Lua/SMTP/host, only strict pure mocks and renderer resources in-process. Two exact declaration targets zero generated, no score.
- V1 retired94e703d623ab323141d71be1f186525edd34395a, V2 retired435297dd4fe0113ffcf3d7c511e02d7cf17a6b72 back to exact base tree03208d02; no automatic trigger remains.

Con #510, total 119/313 contabilizados (95 medidos, 24 cero, 194 restantes). Los cuatro scopes anteriores y sus snapshots permanecen intactos; el fichero NotificationsTests.cs no está en ningún selector histórico, por lo que no se modifica ninguna otra guarda previa. Este quinto scope sólo añade sus cinco FQN y exacta distribución [5,5,3,3,5]. No se agrega score ni se ejecutan pruebas en producción.

### #511 — lab-custom-field-boundaries

- V2 [run 52509979527](https://github.com/sergteje/Arquitectura/actions/runs/52509979527), commit `fe78e89c2cd2c802b9b7c26dcc74c14f2ab6b0e6`, job162453033401, ZIP18139507678 783046B SHA256 `299dd8695c879a0ab3400744b56d27cf718a3c140781650e376dd711a21495e0`, CRC22/22, expiry2027-01-05T11:25:00Z. XML10/10 únicos Pass, MTP10/1801,52.9998260s, raw 5/5 de mutantes válidos de validadores.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|---:|
| LabCustomFieldHandlers.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| LabCustomFieldValidators.cs | 5 | 0 | 0 | 0 | 0 | 2 |
| LabCustomFieldContracts.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- V1 run52509160786 SHA986de357843e6fdc1226ec213000add35a4c8b13 job162450216212 ZIP18139137322 779856B SHA256 571a21d5784a8ccafcd9e500a99acfb72d42ece3c0c2dd4e0b9fd7f188dd229b CRC22/22, exact7/1798, 0K/0S/5NC/0T/0CE/2I,61.3080648s. V2 three new direct transport contract tests in LabCustomFieldServiceTests, preserving originals and LabCustomFieldRulesTests, exact10/1801, 5K/0S/NC/T/CE/2I on same valid denominator. Two declarative/forwarding targets zero generated, not a score.
- Actual KilledBy relevant: #161/#162 CreateFieldContractRequiresOrganizationAndBodyIndependently; #164/#165/#166 UpdateFieldContractRequiresPositiveIdsAndBodyIndependently. The third direct test covers query shape; no fake score for ignored or zero-generated targets. Pure validators and existing service/handler mocked repo tests, no live host, SQL, filesystem or network; already-measured LabCustomFieldRules excluded from mutation set.
- LabCustomFieldServiceTests historical scope lab-request-service-validation baseline1→4 changes future selection but that scope has no exact hard count guard; preserve older accepted proof, do not claim rerun. Both triggers retired forward V1 f24e7f6beed550fc4115898d78f889cb9b8f1c54, V2 4317b20882433e4f05f4de4c0db648fddfabee55. Proof base df9775c0a718ceda1172df081448a47b6fc6b4de.

Con #511, total 122/313 contabilizados (96 medidos, 26 cero, 191 restantes). Se conservan las 43 pruebas históricas/preparadas previas, sus conteos, SHA y score; se incorpora una nueva prueba verificada. Ninguna guarda histórica exacta adicional cambia. No score agregado ni ejecución de producción.

### #512 — organization-repository-contracts

- V3 [run 52511597988](https://github.com/sergteje/Arquitectura/actions/runs/52511597988), commit `1dce1e9c31778263cfcc87f1afd010b8e2ba408e`, job162458468417, ZIP18139334348 856056B SHA256 `d4dab7567daa6cb5b1b897b1b0f286546740bc60dd21d6a64260d701f2464fb7`, CRC24/24, expiry2027-01-05T11:35:34Z. XML116/116 únicos Pass, MTP116/1815,84.7988433s, raw 139/148 =93,92%.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|---:|
| OrganizationRbacRepository.cs | 54 | 2 | 0 | 0 | 0 | 6 |
| OrganizationRepository.cs | 5 | 0 | 0 | 0 | 0 | 3 |
| DocumentSeriesRepository.cs | 32 | 2 | 0 | 0 | 0 | 4 |
| OrganizationSettingsRepository.cs | 38 | 3 | 0 | 0 | 0 | 4 |
| WorkContextRepository.cs | 10 | 2 | 0 | 0 | 0 | 4 |

- V1 run52509706619 SHAf3f0726c2536a478ca683e517b1059b879d015bf job162452087145 ZIP18138913768 844823B SHA256 0b55bfd68ed92d3c3fc80c9f14f28e9defaf122c15190aa252589491dc5c93b0 CRC23/23, 99 Pass but 96 unique xUnit display names (three invitation/two settings rows truncated into duplicate names), MTP99/1798,85.5701240s; verifier failed uniqueness, raw109K/39S/0NC/T/CE/21I not accepted. V2 short explicit labels for 19 existing argument rows, preserves original inputs and error assertions; independently stripped labels/diagnostic argument verified full original file byte-equivalent. V2 run52510561711 SHA897824d25b4a30fd4bf27d29b4812c0bc3fa6b10 job162454982491 ZIP18139778734 845975B SHA256 ebb9c4982e8482d62e206538e3849ae6afcd916c6baa1f60878079f033e7cd36 CRC24/24 duration56.8288128s, 99 unique Pass MTP99/1798, identical raw109/148 accepted. Uniqueness verifier unchanged.
- V3 17 new meaningful cases; 116/1815 and139/148, no original removed, same valid denominator. Actual KilledBy relevant to the selected FQNs (30 new kills explicit open/token, flags, bounds, mixed rows, safe diagnostic category/log). Strict mocked IDbConnectionFactory returns mocked DbConnection and DbCommand; real Dapper against in-memory DataTableReader, no actual SQL network, live host or stored procedure execution. Helper fixtures are provenance inputs only, not targets.
- Eight static JsonOptions boolean survivors #20/#21, #84/#85, #154/#155, #199/#200 have empty coveredBy, not demonstrated equivalent; retain in denominator. #175 optional configured page-size range logically redundant under consistency invariant (effective always10–100 and configured non-null equals effective), retained. No score inflation, no production or test database claim.
- No older selected class in historical scopes/guards; no additional old strict count changes. Retired V1 23d24a43e42266ab116914ecb2a802cdf0eb895e, V2 d42e73686df6f57330bb8d0c2e0cdcc0b81dbf5f, V3 dd5fab23af3931a4432b350e3129225756a07e6b all return to base tree5ef9abf4be1dc0b5c7ed3d2e0e590f5515a8c977. Proof base df9775c0a718ceda1172df081448a47b6fc6b4de.

Con #512, total 127/313 contabilizados (101 medidos, 26 cero, 186 restantes). Los 44 snapshots anteriores se conservan exactos; se incorpora una nueva prueba verificada. Ninguna guarda histórica exacta adicional cambia. No score agregado ni ejecución de producción.


### #518 — infra-cache-persistence

- V2 [run 52533137275](https://github.com/sergteje/Arquitectura/actions/runs/52533137275), commit `c24b13a0c6a2e252fcf7a4d5f4f16b5fbe31499d`, job162531487058, ZIP18148932891 863946B SHA256 `c96840a1f703b0529f8f25fda3b5b5eaf91ba3481205348d58854e6e5a7548f0`, CRC24/24, expiry2027-01-05T13:44:25Z. XML24/24 únicos Pass, MTP24/1870,60.5451022s, raw 77/78 =98,72%.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| RedisCacheService.cs | 47 | 1 | 0 | 0 | 0 | 23 |
| UnitOfWork.cs | 23 | 0 | 0 | 0 | 0 | 12 |
| DbConnectionFactory.cs | 7 | 0 | 0 | 0 | 0 | 2 |

- V1 run52532350437 SHA2f984867f6b48000afcdb52229442d11a9f1e9cc job162528779941 ZIP18149691119 857503B SHA256 dbbb9a595dea60fdf89980e8ba36f156336ca34bc686cc2e94b6ce9d7df9bd8a CRC24/24, 16/1862, 50.7788880s, 61K/15S/2NC/0T/0CE/37I =61/78. V2 ocho casos nuevos manteniendo los 16 originales, 24/1870 y77/78 mismo denominador.
- KilledBy relevante para los 77: #78/82/83 miss sin log y payload corrupto, #88 TTL explícito/default, #120/#123 generación existente y eviction/miss, #135/136 warning rotación, #1600 configuración, #1616 argumento nulo, #1633 query materializada y asociada a transacción Dapper sintética. Se verifican niveles, excepción original y metadatos de operación/key/prefix. Sin Redis/SQL/Host real; SqlConnection cerrada, mocks y DataTableReader en memoria.
- Residual #132 formato de Guid en rotación N→D; token opaco y namespace aleatorio permanecen, se conserva en denominador sin perseguir formato cosmético. No producto, dependencias ni score agregado. V1 retired02e11c59a66209b554e4173416e0224c9b94f2b3, V2 retired2ae4cb835252e1de1ff65fe333407e89cecffa3b; ambos vuelven a árbol d7b99dd2, cero workflows. Base 2616b54ef9bf06a05b8571c5dc41afb6c94e5889.

Con #518, total 130/313 contabilizados (104 medidos, 26 cero, 183 restantes). Se conservan los 45 snapshots anteriores; las cuatro clases no aparecen en selectores históricos, de modo que no se modifica ninguna guarda histórica.


### #520 — infra-health-checks

- V2 [run 52532898060](https://github.com/sergteje/Arquitectura/actions/runs/52532898060), commit `6103cb674a3b64d21553e5bbd55452089fc0451f`, job162530667342, ZIP18150020951 845261B SHA256 `3046d0cb043271c57fc30753d04907c0d427f8f9b5df74c024be9fdcf26caa5b`, CRC23/23, expiry2027-01-05T13:43:17Z. XML13/13 únicos Pass (9+3+1), MTP13/1862,68.6030964s, raw23/23.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| InfrastructureHealthChecks.cs | 23 | 0 | 0 | 0 | 0 | 11 |

- V1 run52532211457 SHA60c9c4b12faf5d860f9fd051d0f9a8a609c588e2 job162528297073 ZIP18148303284 845184B SHA256 128e9be29ed2c152090716d59ca6bf26151bccc9de680dbda656d9c3373c531c CRC23/23,13/1862,87.8648642s,20K/3S/0NC/T/CE/11I=20/23. V2 refuerza tres aserciones de diagnóstico en tests existentes, sin añadir ni eliminar casos.
- KilledBy directo #749 SQL éxito: ProbeRunsTrivialQueryAndDisposesCommandAndConnection, #760 Redis fallo: RedisPingFailure_IsUnhealthyWithOriginalException, #777 Hangfire fallo: HangfireConfiguredButUnavailable_IsUnhealthy (también verifica excepción original). Solo objetos SQL, Redis y Hangfire simulados, prueba de cancelación pura, sin Host ni servidor real. No se contabilizan archivos fuera del target. No producto, dependencias ni score agregado.
- V1 retired3f5ff06f0812907e7570fda9460665ef91340b5d tree47529f698643b763d3b4462cda289ed0e7a3f52b, V2 retired431169cf9be10a883456adf646fe8ddfaa2f06f6 tree5090b06d9aa81105d59dd2c39c01ee05300d57fd; solo retirada del workflow temporal, cero workflows disparados. Base2616b54ef9bf06a05b8571c5dc41afb6c94e5889.

Con #520, total 131/313 contabilizados (105 medidos, 26 cero, 182 restantes). Se conservan los 46 snapshots anteriores; las tres clases no aparecen en selectores históricos, de modo que no se modifica ninguna guarda histórica.


### #521 — datatable-sql-provider-contracts

- V3 [run 52534182713](https://github.com/sergteje/Arquitectura/actions/runs/52534182713), commit `b803576b2e127ea7950e515ba4b2914fb1c793c2`, job162535067360, ZIP18149648790 903980B SHA256 `2a89284d80a094e17d551b3ef07347d565f4b1f9c02bca1eed4c195b2b2496db`, CRC22/22, expiry2027-01-05T13:51:07Z. XML56/56 únicos Pass (19+37), MTP56/1872,101.6898958s, raw206/212 =97,17%.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| GridQueryPayload.cs | 19 | 0 | 0 | 0 | 2 | 8 |
| WeatherForecastGridDataProvider.cs | 34 | 2 | 0 | 0 | 1 | 3 |
| LabRequestGridDataProvider.cs | 58 | 1 | 0 | 0 | 24 | 1 |
| LabRequestGridRepository.cs | 95 | 3 | 0 | 0 | 3 | 14 |

- V1 run52532439877 SHAe6e65cb5d035006596d749e1e1ec0614245f8eaf job162529088980 ZIP18148693162 882191B SHA256 510213dbe9df6881aa5003ae045e93160672249fa61b7d35314bd5661498c3b1 CRC22/22,46/1862,89.2715702s,116K/44S/52NC/0T/30CE/26I=116/212. V2 run52533470627 SHAc7b1998d4976ac84a66330a6931cd1706ed2c400 job162532626447 ZIP18150222285 899750B SHA256 e4a64faf95de454e4e7252ef157ac00e13303805e20925caa1eae6e9c67bef48 CRC22/22,53/1869,63.6733981s,200K/12S/0NC/T/30CE/26I=200/212. V3 diez casos nuevos acumulados, 56/1872 y206/212 mismo denominador.
- Seis kills nuevos V3 atribuidos directamente: #916/#931 agrupación child-only/vacía; #998/#999 Id explícito nulo/vacío; #1078 revisión conflictiva; #1139 propiedad de la traza. Dapper y proveedores sobre DbConnection/DbCommand sintéticos y filas de prueba, sin SQL/Host real ni ejecución de procedimientos. Cuatro targets medidos; no crédito a archivos fuera del scope.
- Residual #961/#1048/#1163 texto de log; #963 SqlException50003 real no constructible honestamente en fixture sintético; #1073/#1086 solo esquema1 soportado por validación deja literal1. Seis supervivientes retenidos, sin valores artificiales. No producto, dependencias ni score agregado. V1 retired a761fcd456aab207227aac9c5118c44c05f5801d, V2 retired1cb1f59a7bca9e729f0f8331eca2b2bbcfe6243d, V3 retired d664c8aaccaa4af094c36e3c48bbab78be9ade6b; trigger temporal retirado. Base2616b54ef9bf06a05b8571c5dc41afb6c94e5889.

Con #521, total 135/313 contabilizados (109 medidos, 26 cero, 178 restantes). Los 47 snapshots anteriores permanecen exactos; LabRequestGridRepositoryTests27→37 no aparece en selectores históricos y DataTableGridDataTests19 permanece idéntico. Ninguna guarda histórica se modifica.


### #519 — import-stream-guard

- V3 [run 52534551820](https://github.com/sergteje/Arquitectura/actions/runs/52534551820), commit `a2287c3e8162f754b1f13f61e55d5cc16114537e`, job162536335205, ZIP18151190351 967238B SHA256 `56ea6ccc38f435067efd5719a9960910b51e0f417a0de369b9825e723e5b7fe2`, CRC22/22, expiry2027-01-05T13:53:20Z. XML59/59 únicos Pass (35+24), MTP59/1877,109.6472736s. Raw412/479=86,01% incluye 2 timeout; K-only410/479=85,59%.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| ImportFileReader.cs | 95 | 22 | 11 | 0 | 22 | 21 |
| ImportInputStream.cs | 21 | 13 | 3 | 0 | 1 | 4 |
| ImportReadLimits.cs | 69 | 0 | 0 | 0 | 0 | 1 |
| XlsxPackageGuard.cs | 225 | 18 | 0 | 2 | 30 | 6 |

- V1 run52532329868 SHA d7b9f26c420f3ff078424d178a70daca939d0ae4 ZIP18149601388 SHA256 b8c58ed989064161c203dfed39e7b43afd0dfdc8a445d7353e5ad2fe221b6270, CRC22/22,44/1862,353K/108S/16NC/2T/53CE/32I. V2 run52533300788 SHAfded101b4c728cfbb582f9cccb42af7c17b32b8e ZIP18149902950 SHA256 213611a254edc50b67149dc09845a72f7019e3e780186c9049ab9182ea3f4245, CRC22/22,54/1872,402K/61S/14NC/2T/53CE/32I. V3 conserva44 originales, +15 casos; 8S→K con atribución directa.
- Pruebas puras en memoria sobre CSV/XLSX real, ZIP/XML y streams sintéticos. V3 hoja oculta/fila vacía explícita, shared string referenciada extensa, CRC de partes binarias incluso vacías, relación padre/escape. Mutantes #885 y #1196 siguen vivos. Timeouts #1194/#1195 bucle EOF línea114; no aserciones demostradas. Conservar 53S/14NC/2T, no afirmar equivalencia universal ni agregado. V1/V2/V3 retired01486d59/a68b7dfa/e02fff1e, sin borrar ramas. Base2616b54e.

Con #519, total 139/313 contabilizados (113 medidos, 26 cero, 174 restantes). Los 48 snapshots anteriores permanecen exactos; las dos clases no aparecen en selectores históricos. No se modifica ninguna guarda histórica.


### #523 — documents-durability

- V2 [run 52536148115](https://github.com/sergteje/Arquitectura/actions/runs/52536148115), commit `a6b83faeb02934e6d5faa010cf0cb9d1bfd023e2`, job162541861668, ZIP18150028631 835084B SHA256 `4b88da31b30c227cc7b1e84c9433f09196410360b8ac6f52f9a1644fbac6e315`, CRC25/25, expiry2027-01-05T14:02:42Z. XML29/29 únicos Pass (8+4+6+10+1), MTP29/1872, 87.1737168s, 58/61 (95,08%).

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DocumentRecoveryService.cs | 19 | 0 | 0 | 0 | 3 | 9 |
| PdfReportDispatchService.cs | 10 | 1 | 0 | 0 | 4 | 8 |
| DocumentRepository.cs | 12 | 1 | 0 | 0 | 0 | 3 |
| PdfReportJobRepository.cs | 17 | 1 | 0 | 0 | 3 | 6 |

- V1 run52535073907 SHAd8afa2ac85b2ffd71758d95f93912a3bd4f06699 job162538148449 ZIP18151730186 820624B SHA256 c92727d0bccf7a1d0b272ce3734c71938c7ad6ed8f7e31673195f9655e5d211c CRC25/25,19/1862,66.2542857s,28K/16S/17NC/0T/10CE/26I=28/61. V2 conserva los19 casos previos y añade10; todos los 17 antiguos NC detectados. Los 30 kills nuevos se atribuyen a tests de cancelación tras claim y durante huérfanos, primera causa, reintento mediante reloj falso, comandos y cardinalidad ADO, token de apertura, estado Pending y excepción original de repositorios/cola.
- Residual #77 asignación de la misma constante DispatchFailed (equivalencia observable); #217/#244 texto de log, excepción original y nivel ya comprobados. Tres S conservados en el denominador, sin perseguir literal cosmético. Cuatro targets medidos; no crédito a otros archivos.
- Fixture Dapper sintético extraído de clase privada de PDF sin alterar sus aserciones; nuevo helper DocumentSqlFixture y logger de durabilidad compartidos sólo por las clases de este scope. Sin filesystem, PDF nativo, red, SQL/Redis live ni host de aplicación (ciclo de BackgroundService con reloj falso exclusivamente). Sin producto/dependencias ni score agregado.
- Base2616b54ef9bf06a05b8571c5dc41afb6c94e5889; V1 retired1f6445721eb396e3fae297fb5fe6a38778b6fbfe, V2 retired6f23f2e2af1dd2d6edc2655269383a6411479209; trigger temporal retirado, cero ejecuciones posteriores.

Con #523, total 143/313 contabilizados (117 medidos, 26 cero, 170 restantes). Los 49 snapshots previos se conservan exactos; las cinco clases no figuran en selectores históricos. Ninguna guarda previa cambia.

### #524 — lab-request-workflow-persistence

- V2 [run 52536313637](https://github.com/sergteje/Arquitectura/actions/runs/52536313637), commit `4418af68a463b90431ae30f5dcbb95e458406a4f`, job162542410829, ZIP18149539433 851911B SHA256 `65694560f8121cf4ede2d34d8aa699c6cde87079144354ad91d6d73475f2b169`, CRC24/24, expiry2027-01-05T14:03:35Z. XML40/40 únicos Pass (1+18+17+4), MTP40/1867,81.9931622s,102/112 (91,07%).

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| LabRequestSubmissionRepository.cs | 28 | 4 | 0 | 0 | 0 | 6 |
| LabRequestTransitionRepository.cs | 48 | 5 | 0 | 0 | 0 | 8 |
| LabRequestCorrelation.cs | 7 | 0 | 0 | 0 | 0 | 1 |
| LabRequestOutboxRepository.cs | 19 | 1 | 0 | 0 | 2 | 2 |

- V1 run52535493925 SHA92a667e6641d09c28e8b94a834e10454633b14f7 job162539594797 ZIP18148839535 846807B SHA256 8fa896832b2c6c1fd9ca09e4022c49d5954c7b9c8a2171f5c27d8a686db84813 CRC24/24,35/1862,56.8280329s,88K/24S/0NC/T/2CE/17I=88/112. V2 conserva35 casos y añade5; 14 kills atribuidos a límites de claim, SP y token de apertura, metadatos, rechazo/rollback, correlación válida/malformada, proyección privada fail-closed y replay.
- Residual #559/#560/#683/#684 opciones de serialización JSON; #691 condición null en el payload; #402/#593/#596/#740/#743 texto de log. Diez S conservados, sin equivalencia universal ni persecución cosmética. Cuatro targets medidos, sin crédito de otros archivos.
- Test classes puras sobre ADO, Dapper y transacción sintéticos, sin SQL/Host/servicios reales. El helper compartido LabRequestSqlFixture registra token de apertura (mismo Task completado) y extrae AssertProcedure sin retirar aserciones originales. También se usa en los scopes históricos #511/#512/#518; sus clases y contadores previos permanecen exactos, y sus snapshots son evidencia histórica, no se reejecutan retroactivamente ni se alteran. Full CI ordinaria valida la compatibilidad del helper. Sin producto/dependencias ni score agregado.
- Base2616b54ef9bf06a05b8571c5dc41afb6c94e5889; V1 retired8db385717a65b55bb27b310042100f59db4e0ff1, V2 retiredf07460f520244e603c8d0d91474375a031ac676d; trigger temporal retirado, cero ejecuciones posteriores.

Con #524, total 147/313 contabilizados (121 medidos, 26 cero, 166 restantes). Los 50 snapshots anteriores se conservan exactos; las cuatro clases nuevas no aparecen en selectores históricos y ninguna guarda anterior se modifica.


### #525 — host-jobs-state-boundaries

- V2 [run 52537616539](https://github.com/sergteje/Arquitectura/actions/runs/52537616539), commit `4d03bec14e37329ccd273bf7184b0fe5ff9abffc`, job162546828672, ZIP18151448077 850495B SHA256 `b174492d308c6d2b4629662b7f37a368f84fc6cc0addfd03e38bee164d6edec5`, CRC23/23, expiry2027-01-05T14:09:59Z. XML19/19 únicos Pass (5+10+4), MTP19/1866,73.6378534s,75/75 válidos.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| HangfireJobsService.cs | 37 | 0 | 0 | 0 | 0 | 5 |
| HangfireJobsStore.cs | 20 | 0 | 0 | 0 | 0 | 4 |
| JobQueryRules.cs | 18 | 0 | 0 | 0 | 1 | 3 |

- V1 run52536517646 SHA9d1b03f7141348a44c5f4b803f9ac2e67d3c9cc2 job162543060964 ZIP18150927201 845659B SHA256 bc0dc87604b05da45b5672cf1eeb462f7fd85ab97960c8f95d8ba805a3ec8af8 CRC22/22,15/1862,68.7986474s,68K/7S/0NC/T/1CE/12I=68/75. Cuatro nuevos Facts puros en V2. Los siete S→K atribuidos a tests relacionados: #291 lista recurrente mixta/vacía, #306 cola whitespace fallback, #349 historia nula con estado autoritativo, #357/#361/#363/#367 diagnóstico paginación y límites inclusivos. Tres targets medidos; sin crédito a otros archivos.
- IHangfireJobsStore/JobStorage/IMonitoringApi/IStorageConnection simulados, sin SQL/Hangfire reales ni host. JobsApiTests permanece idéntico; una clase diferente de ese archivo se utilizó históricamente para seguridad. Nuevo JobsStateBoundaryTests aislado. No producto, dependencias ni score agregado.
- Base2616b54ef9bf06a05b8571c5dc41afb6c94e5889; V1 retiredf2c800dd31ca7435dba10dd581cd36cd4709b6ec, V2 retired754f12c2494b57646c9060c83d032fda9474f93d; trigger temporal retirado, ramas conservadas.

Con #525, total 150/313 contabilizados (124 medidos, 26 cero, 163 restantes). Los 51 snapshots previos se conservan exactos; las tres clases no figuran en selectores históricos y ninguna guarda anterior se modifica.


### #526 — labrequest-projection-contracts

- V3 [run 52539239964](https://github.com/sergteje/Arquitectura/actions/runs/52539239964), commit `3cf6c9bff99fa565fba52bca12defe55f9f59414`, job162552417105, ZIP18150914471 894744B SHA256 `8259078952fdeafb6bba26c99a5443b919cf1ff99ebc9f4cdaa8ca31abdf4555`, CRC27/27, expiry2027-01-05T14:18:37Z. XML56/56 únicos Pass (24+1+3+4+10+12+2), MTP56/1931,67.7027827s,195/206 (94,66%).

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| LabRequestRepository.cs | 131 | 5 | 0 | 0 | 15 | 4 |
| LabRequestTraceRepository.cs | 63 | 6 | 0 | 0 | 14 | 3 |
| LabRequestReportReader.cs | 1 | 0 | 0 | 0 | 0 | 0 |

- V1 exact run52537041334 head d297a18bc323bef01fbb7e088a9bcf1ff06432f3 job162544859429 ZIP18149759361 882828B SHA256 05abdd07e37976c12546711c51726bb9183218d4fec0b8a9b853266f9f1c5a54 CRC27/27, XML46 Pass MTP46/1921,64.7104035s,146K/60S/0NC/T/29CE/7I=146/206. V2 run52537984589 head af1491a8199b8d80501e469beb0440ead1904148 job162548104095 failed compile before tests (namespace Modules resolves sibling Arquitectura.Tests.Modules), ZIP18151123950 17920B SHA256 d757e898866f05e21502df447a8e0a94653256d55d6cf4fbb720502cefae2a82; no score. V2b exact run52538394061 head9508404e085f07a2bfe3b0eeb4da6c25da3abcdc job162549508281 ZIP18150399445 894497B SHA256 ff02edd32eba467dea7d361331972508d63512e75c2ce4424761052383d97c38 CRC27/27, XML56 Pass MTP56/1931,68.1164068s;192K/14S/0NC/T/29CE/7I=192/206. Three global:: namespace qualifications fixed V2 compilation. V3 same56 and denominator, three further related kills.
- V2b 46 related S→K for explicit actor/query parameters, page bounds and trace projections; V3 #419 audit page, #498 explicit Dapper actor, #618 classified SqlException related assertions. Residual #404/#405/#597/#598 static JSON options; #545/#607 removed explicit OpenAsync potentially downstream Dapper opens a closed connection; #611 null payload raises exception but Result failure remains; #555/#558/#619 logger text; #652 compare after distinct id. All 11 survivors retained; no blanket equivalence claim.
- Pure mocked IDbConnectionFactory and DbConnection/DbCommand, actual Dapper parameter binding with in-memory DataTableReader, mocked report-source repository. No actual SQL/network/filesystem/host/PDF. Three measured targets; no credit to other report entries. No product/dependency changes, no global score.
- LabRequestSqlFixture proof f0a8e8897cfa8478982885256125d1b89f578521 differs from integrated additive #524 helper 76c6948cab6a5dd7528834362cd95ff6acef43e3 (records OpenAsync token, preserves completed Task and all original AssertCommand assertions). Exact historic proof remains immutable; actual ordinary CI required for merged helper compatibility.
- Historical lab-pricing-custom-fields (22 LabRequestRepositoryContractTests, 10 LabCustomFieldRepositoryTests) used both classes. ContractTests grows 22→24; future dynamic fixed-scope rerun selects 45 rather than historic43 cases (6+7+10+24), no historical per-class hard guard exists. Preserve all original assertions, old scope selection and immutable proof snapshot, no retrospective rerun or score update claimed.
- Base0fc18338fb827a9ffadff820e4f67ad3b249f70a. V1 retired c2a5311e765ad324718eb6db3ebb898bbd74f211, V2 retired353d555eaffc269bfe1329ea28d8dce84d4595e2, V2b retired3cb2cf753a20add197810eae5f5b98c1b47f61ec, V3 retiredf3aae43e088d66a3d5dfe33fb2c2b72f969d9ec8 (base tree restored); triggers retired forward, branches retained.

Con #526, total 153/313 contabilizados (127 medidos, 26 cero, 160 restantes). Se conservan exactos los 52 snapshots precedentes; la guarda histórica de lab-pricing-custom-fields permanece dinámica y su cambio de recuento se documenta arriba. La nueva guarda exige 56 casos en las siete clases.


### 528 — datatable-export-composition-repository

- #528 datatable-export-composition-repository: [run 52543718700](https://github.com/sergteje/Arquitectura/actions/runs/52543718700), SHA `a1db5fe909af6b2422a0767e6eeac9a3c9a590c4`, job162567847873, ZIP18155165050 931421B SHA256 `af10bf8ca84936b9c7fda7881d3a57702ce658df571d22021716d02dca640577`, CRC23/23, expires 2027-01-05T14:43:51Z; XML70/70 unique Pass, MTP70/1962, 97.5775055s, 131/136 (96.32%), raw 131K/5S/0NC/0T/0CE/35I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DataTableRepository.cs | 107 | 2 | 0 | 0 | 0 | 31 |
| BackgroundJobExportJobQueue.cs | 4 | 1 | 0 | 0 | 0 | 3 |
| DataTableExportOptions.cs | 1 | 0 | 0 | 0 | 0 | 0 |
| DataTableModuleExtensions.cs | 19 | 2 | 0 | 0 | 0 | 1 |

- V1 run52541715389 SHA18f88f9068c93797e9852537e755d31cf0bfbfe3 job162560982282 ZIP18151414607 906043B SHA256 d18145c2958f8f8943b7219fa6a826e558811f3ff5fa582a1b7446b7ab67acde CRC23/23,62/1954,64.7699606s,18K/30S/88NC/0T/CE/35I=18/136. V2 initial compile failure CS0246 missing using run52542782066 SHA3352fa3b15e3fb32a652786d1e1de2fabe3fec0e ZIP18153952270 SHA50782914a1f3c870f11e643f17553467cfbd75c4730116ad0f5a110f08158f32 CRC15/15; V2b compile failure CS8122 expression tree is null run52543177452 SHA60b25b0c1134cf674878b48584d5a67710ca2351 ZIP18155080023 SHA56c98f1b25deeccf597fa96b7d2d26066ca7eb9e0a0b30b586fec5bc2b6fc7d9 CRC15/15; no baseline or score in either failed run.
- V2c 113 new K related to eight new public Facts. Four existing pure test bodies extracted byte identical from DataTableExportTests and DataTableInfrastructureFailureTests, 8 net new, no original assertion removed. Historical #521 LabRequestGridRepositoryTests37 same count and original assertions despite additive fixture exposure; old proof remains exact, new shared helper blob 83875afd52eb3e627a04bb363760e57d2345493d. DataTableExportTests previously helper input but not a selected FQN; moved bodies preserve coverage, no retrospective rerun claimed.
- Residual DI #1/#2 ThrowIfNull public contract untested, #28/#664 diagnostic strings, #545 empty preference DTO defaults observably unchanged. Keep all5 survivors, no global score. Mock/synthetic ADO and composition, no actual FS/SQL/host; no product/dependency changes.
- Retired d796fc5b7ee4e3e972efeee83b574a756598f6b5 / 72a485070449b08ba88d08202655a3cf070113ff / 01fce8c5ffeaf888fb762a01312a3a2453f41644 / 5240634c8fe88d5b5888beda3782d4f00df42309 forward, branch retained.
- Base b602a08b90405ff374da1388aa3236809a5dae40; exact 45 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 157/313 contabilizados (131 medidos, 26 cero, 156 restantes).


### 529 — labrequest-import-reader

- #529 labrequest-import-reader: [run 52542431626](https://github.com/sergteje/Arquitectura/actions/runs/52542431626), SHA `5e6cdac363ecd1447a9a771db603c4a5a5de123f`, job162563399473, ZIP18152897595 852110B SHA256 `def4461afe194e4b529cf991b8414f9330b2b58bcb4f3ccccb07257e7012b8b4`, CRC21/21, expires 2027-01-05T14:36:35Z; XML33/33 unique Pass, MTP33/1921, 77.8133824s, 107/107 (100.0%), raw 107K/0S/0NC/0T/2CE/11I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| LabRequestImportReader.cs | 107 | 0 | 0 | 0 | 2 | 11 |

- V1 combined run52540719015 SHAa7ae3201fec5e30bbbb2ff55ea9472fbc8048979 job162557509571 ZIP18151419227 887672B SHA256 60a468ade6d33f0cab5e81c3b3c2683bd54ee63c025c09d9e4afbd894e87a0ad CRC22/22,49/1921,100.9592861s raw247K/0S/18CE/14I contaminated attribution: all140 repository mutants included unrelated reader tests, 26 solely unrelated. NOT accepted as combined canonical measure.
- V2A run52541605184 SHAfd02b5ec279609fd7536f7675e6d3b4c234f9724 job162560592090 ZIP18151983420 851589B SHA256 c5c796cdb46ec8a0e4f430edb49dac32f9a23ee196959ee47746d0dc9744b802 CRC21/21,33/1921,58.2900530s raw107/107. V3A all same own class, 6 static IDs29–34 same seven names/no coveredBy; raw107/107 is not a semantic100% claim. Existing assertion strengthened to 500 valid, 500×16 ragged row feedback, 501 terminal; all33 retained; no count change in historical reader selector.
- Pure existing reader test, separate reader and repository proofs only. No live SQL/network/FS/host or product/dependency change. Retired combined V1 857461b544033284d5f98d52fb67cb0abc346e44; V2A 91504c8412c8bc655f4e55845aeb2f0a9a8c743e; V3A c1fffc840f7134277f9cbcc12d1e5cb1a01f6a6e.
- Shared LabRequestSqlFixture proof f0a8e8897cfa8478982885256125d1b89f578521 differs from integrated additive #524 helper 76c6948cab6a5dd7528834362cd95ff6acef43e3: records OpenAsync token, preserves completed Task and all original AssertCommand assertions. Historical proof immutable; ordinary integrated CI required. Exact proof/current blob: f0a8e8897cfa8478982885256125d1b89f578521/76c6948cab6a5dd7528834362cd95ff6acef43e3.
- Base 0fc18338fb827a9ffadff820e4f67ad3b249f70a; exact 33 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 158/313 contabilizados (132 medidos, 26 cero, 155 restantes).


### 529 — labrequest-import-repository

- #529 labrequest-import-repository: [run 52542428126](https://github.com/sergteje/Arquitectura/actions/runs/52542428126), SHA `d090b9e13f946ab3768aeab3110f955e7d9a8457`, job162563388779, ZIP18154170704 850574B SHA256 `7fce8465c24350bfc2abef74f461e906c63817f71cc7e3c68380fdfe1fe2982a`, CRC21/21, expires 2027-01-05T14:35:51Z; XML20/20 unique Pass, MTP20/1925, 59.9892007s, 135/140 (96.43%), raw 135K/5S/0NC/0T/16CE/3I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| LabRequestImportRepository.cs | 135 | 5 | 0 | 0 | 16 | 3 |

- V1 combined invalid attribution see sibling reader snapshot. V2B run52541607883 SHA0679fb800b177b82987edf6166f798ead46de606 job162560600953 ZIP18153356905 846202B SHA256 e7f1c58c275cc8cdc31e7b30c351842064c1c71f2e9f31c1250b354da84b074a CRC21/21,16/1921,61.0999667s,114K/26S/16CE/3I=114/140; all26 falsely solely reader-killed in V1 now survivors.
- V3B 21 new kills via 4 related direct Facts (5 bounds+SHA/mixed rows,8 sheet/text,7 code/field,1 committed errors); all KilledBy repository class only. Residual #149/#150 static JSON options, #178 row count OR redundant under constrained rows, #294 OpenAsync downstream Dapper opens (not equivalence assertion), #307 log string. Five retained, no global score.
- Synthetic Dapper repository contracts, no SQL execution/network/FS/host or product/dependency change. V2B retired50f5e67a45e84c10d9c3d5c4575b17439a86e9a7; V3B retired797d1ef6f6979c1569bc888eaceea6c826a14698.
- Shared LabRequestSqlFixture proof f0a8e8897cfa8478982885256125d1b89f578521 differs from integrated additive #524 helper 76c6948cab6a5dd7528834362cd95ff6acef43e3: records OpenAsync token, preserves completed Task and all original AssertCommand assertions. Historical proof immutable; ordinary integrated CI required. Exact proof/current blob: f0a8e8897cfa8478982885256125d1b89f578521/76c6948cab6a5dd7528834362cd95ff6acef43e3.
- Sibling reader test input changed only by strengthened existing reader cases. This repository selector excludes reader class; exact repository proof measured independently, not combined. Historic test input blob remains documented, no retrospective rerun. Exact proof/current blob: 441280dd4064b63093fd2cce33ae50d84fc85b02/ae4e41eaa5e4e60b3122acea33a9f4f3266377e2.
- Base 0fc18338fb827a9ffadff820e4f67ad3b249f70a; exact 33 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 159/313 contabilizados (133 medidos, 26 cero, 154 restantes).


### 530 — host-http-defense-boundaries

- #530 host-http-defense-boundaries: [run 52542695855](https://github.com/sergteje/Arquitectura/actions/runs/52542695855), SHA `8d671bf5445effb03ea7c9cef9344ba94003072d`, job162564309254, ZIP18154555516 869824B SHA256 `2c1cd73ca62d8483f020031e0cc64018442b78f36bb3fc8dd7e8f1d1745a6824`, CRC22/22, expires 2027-01-05T14:38:02Z; XML28/28 unique Pass, MTP28/1939, 46.8439724s, 74/86 (86.05%), raw 74K/10S/2NC/0T/6CE/8I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| GlobalExceptionHandler.cs | 33 | 8 | 2 | 0 | 4 | 4 |
| SecurityHeadersMiddleware.cs | 35 | 2 | 0 | 0 | 2 | 3 |
| HangfireDashboardAuthorizationFilter.cs | 6 | 0 | 0 | 0 | 0 | 1 |

- V1 rejected run52540726830 SHA56fe4ec1c16f451cb7d0b4affa6ecbfd99e90518 job162557537643 ZIP18153650749 855874B SHA256 2a18cfc772b3c91c7e6c9b9072ea03d74d217bf0f62bda3482fb27ceacd124cf CRC21/21 XML15 Pass but MTP10/1921 due nonserializable MemberData exceptions; verifier rejected, no score. V1b run52541790849 SHAe120dbf4b1d902734e4301c41f415d9c9485afda job162561224193 ZIP18151554333 858687B SHA256 87490653cedb534fd515750be36a45e5abcd0782cb648de8b5d107b4c0f64a1f CRC22/22,15/1926,51.4599369s,33K/16S/37NC/6CE/8I=33/86. Six string InlineData preserve exact exception types/messages/status/assertions and separately discover.
- V2 41 related new kills (8S,33NC→K; 2NC→S logger), 13 added cases from V1b and five extra discovery cases; 3 host-dependent original Facts remain unchanged/excluded. Residual #553 overwritten media, #580–584 invalid URI, #557 status fallback, #565 redundant First, #589/#592 unreachable403/503, #723/#724 diagnostic logger. Observed real application/json and RFC URI defect tracked separately #534; this snapshot strictly historical source before that fix, no mutation claim for corrected source.
- Pure DefaultHttpContext/MemoryStream/mock JobStorage, no live host, no product/dependency changes, no global score. V1 retired32535bc88238b304bfe62ab10108666f27ec283e, V1b retired954013c67acd2038fe9dd3155cfefe1060218de2, V2 retired145bc305fa4c42692f25ddcda78a48bb2ac8412d.
- Base 0fc18338fb827a9ffadff820e4f67ad3b249f70a; exact 11 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 162/313 contabilizados (136 medidos, 26 cero, 151 restantes).


### 532 — infra-observability-safety

- #532 infra-observability-safety: [run 52549337797](https://github.com/sergteje/Arquitectura/actions/runs/52549337797), SHA `c6aa84a8e9568b91de101f9289c0c1ab46ceb237`, job162587255113, ZIP18157110975 888383B SHA256 `93beb23bd7f86e02c10be8be82dbe65586698562087111dac0f19859d8e089d8`, CRC22/22, expires 2027-01-05T15:13:53Z; XML26/26 unique Pass, MTP26/1968, 76.2880031s, 50/61 (81.97%), raw 50K/11S/0NC/0T/7CE/11I.
- Superseded V3b exact head fff3a32a06984858b183b35079f26d3508ae69e3 tree defd92ec79e9b27d1232174fceb39e9bf2b5ef19, run52544802408 job162571598052 ZIP18153987503 888346B SHA256 e1182f94eaaaef4c44e09a87904017ee0392bf2a95bccebbb2b6c08f8cac98e7 CRC22/22 expires2027-01-05T14:48:46Z, elapsed53.3171809s, XML26 unique Pass (13+13), MTP26/1968, 50K/11S/0NC/T/7CE/11I=50/61. V3b test DurableJobTraceTests c75e9a963c922c8aaaca994e9f361526a63ddfc5; LoggingBehavior tests unchanged a598ac7f9ca65c43cffa8a534cc1c99716660a19. Retired1e642ab78661cfc0970004ce417d9bc0e787276b.
- Full combined candidate109f4cc1b64fcde32c30206efcfba997e247dc0d, synthetic088df83ba8958af1939200908077311ab02fd5ff, Integration run52548107996 job162583988305 ZIP18157350460 319896B SHA256 c3a117ef167f94da6de916aada7c93b424991c5678f226e206f0e6f5cba5615f CRC4/4: ordinary2045=1988 Pass+56 Skip+1 Fail, exact DurableJobTraceTests.HierarchicalServerContextIsNotPersisted expected Hierarchical actual W3C. Full host test execution has process default W3C; no product defect or retry claimed.
- V3c uses CreateActivity and explicit per-instance SetIdFormat(Hierarchical) before Start; keeps both hierarchy and CaptureServerTraceParent null assertions; no changes to global Activity defaults or production, no race introduced. Microsoft Activity.SetIdFormat docs specify precedence over ForceDefaultIdFormat. Exact same target files and every mutant ID/status pair as V3b, 50/61 and raw category counts unchanged. Retired5bb4fd69a1ba73f51908ed2496ddf5b4618db3c1. Full integrated CI required.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DurableJobTrace.cs | 34 | 4 | 0 | 0 | 5 | 4 |
| LoggingBehavior.cs | 16 | 7 | 0 | 0 | 2 | 7 |

- V1 run52542346394 SHA f3dcbdf50464f54f2a720d219aef544166450215 job162563105076 ZIP18154720036 877917B SHA256 fa611fb340da49c7e80ac612db36c963db3df7dae26788217f420e08f24e4bfc CRC21/21, XML12 Pass but only10 unique due truncated long theory names, MTP12/1954,76.8568586s raw37K16S8NC7CE11I NOT accepted score. V2 label-only fix run52543351598 SHAa6abc66f4166203ec81862c9821f73d27798022e job162566579738 ZIP18154076630 878622B SHA966b8eb9a5a79abfdb43f081248d02ce2d6a689fcbd444e797a1db3b853ca406 CRC22/22,12/1954 unique,49.5266179s 37/61. V3 run52544204346 SHA10e4bbb0228ab19ded65787f08ca4da0341125ba job162569542900 ZIP18153004231 17916B SHAd5065091200749394f01c3c29b64eec13d4f2011c9f39741887cfa3f168e5307 compile xUnit2031 on four Assert.Single.Where, no baseline/mutations.
- V3b equivalent overload fix; 13 new kills clearly related direct tests (#13/#22/25/26/29/33/36/38/41/43 logging, #1357/1394/1397 trace). 7 logging message/elapsed-stop/nullable redundant and 4 parser guard redundancy #1359/1372/1392/1393 survivors retained, no equivalence claim. 14 net new cases (9→13,3→13), original8 InlineData labels only; other classes of NotificationsTests bytes identical and historical #510/#509 FQN counts unchanged, whole-file historic evidence immutable.
- Pure in-process no network/host/DB/FS/native, no product/dependencies. Retired V1 0fe33255a3347bed9bc011d616259dde96f87315, V2 47412144c737fa78aa56c40b633fd3d59debebd3, V3 bf95ab98780d11410fa31705fa5112cff428d7e7, V3b 1e642ab78661cfc0970004ce417d9bc0e787276b.
- Base b602a08b90405ff374da1388aa3236809a5dae40; exact 15 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 164/313 contabilizados (138 medidos, 26 cero, 149 restantes).


### 533 — notification-durable-consumer

- #533 notification-durable-consumer: [run 52544371475](https://github.com/sergteje/Arquitectura/actions/runs/52544371475), SHA `e35313c91a723b99bb178401b115bfc48f18327b`, job162570127121, ZIP18153832736 825039B SHA256 `3438a550b06c95b9b443d2a2ea79feaddca675ee550f4682d0fae04fe515fc22`, CRC21/21, expires 2027-01-05T14:46:54Z; XML13/13 unique Pass, MTP13/1954, 58.3784876s, 15/17 (88.24%), raw 15K/2S/0NC/0T/0CE/3I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| LabNotificationOutboxConsumer.cs | 15 | 2 | 0 | 0 | 0 | 3 |

- V1A run52543625246 SHA77f91916d9f3824a8fe14d55832f8e6f91c1fd54 job162567531959 ZIP18153409847 824371B SHA256 420236e3409ceb05afca59a4e5a32137f8aa5850a71c4bac617517db3424a965 CRC21/21,13/1954,45.4693514s 9K/8S/3I=9/17.
- Six additional kills #10/14/17 invalid asymmetric/zero and #19/21/24 cancellation precedence/deadline warning, related two enhanced existing tests. Residual #20/25 warning strings only, retain two. Historical organization-inbox strict count13 unchanged; proof historic test blob remains exact, no retrospective rerun. No combined score with repository scope.
- Pure strict repo/wake mocks+FakeTimeProvider, no real network/host/FS/SQL. No product/dependencies. V1A retired aa6be01fa00a1f9aa98e9dd65a69dfb8baa47725; V2A retired 2f3cdfe6e111df2ceb5f07f0d8655fad53d157b5.
- Shared LabRequestSqlFixture proof f0a8e8897cfa8478982885256125d1b89f578521 differs from integrated additive #524 helper 76c6948cab6a5dd7528834362cd95ff6acef43e3: records OpenAsync token, preserves completed Task and all original AssertCommand assertions. Historical proof immutable; ordinary integrated CI required. Exact proof/current blob: f0a8e8897cfa8478982885256125d1b89f578521/76c6948cab6a5dd7528834362cd95ff6acef43e3.
- Base b602a08b90405ff374da1388aa3236809a5dae40; exact 25 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 165/313 contabilizados (139 medidos, 26 cero, 148 restantes).


### 533 — notification-repository-contract

- #533 notification-repository-contract: [run 52543627796](https://github.com/sergteje/Arquitectura/actions/runs/52543627796), SHA `0860a06f1b14ed565c910569063ea7d658498d45`, job162567539914, ZIP18153614438 826251B SHA256 `5d13c00b1abddfd25c7c493e855dc7b2530070499043ea1c4b514be97f08e515`, CRC21/21, expires 2027-01-05T14:42:23Z; XML15/15 unique Pass, MTP15/1954, 41.9792293s, 12/21 (57.14%), raw 12K/9S/0NC/0T/7CE/2I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| OrganizationNotificationRepository.cs | 12 | 9 | 0 | 0 | 7 | 2 |

- V1B accepted unchanged, no V2B. Own class only. Residual #26/#27 static JsonOptions, #34 OpenAsync deletion downstream Dapper opens (not equivalence assertion), #36/#37/#48/#49 diagnostic reason labels, #52/#55 generic log literal; retained 9, no artificial log/flag chase.
- Strict factory/ADO in-memory Dapper, no real SQL/network/host/FS, no product/dependencies. No combined score with durable consumer scope. Retired1c916650cfd3c6e00c3ddae45fda28f502a49db3.
- Shared LabRequestSqlFixture proof f0a8e8897cfa8478982885256125d1b89f578521 differs from integrated additive #524 helper 76c6948cab6a5dd7528834362cd95ff6acef43e3: records OpenAsync token, preserves completed Task and all original AssertCommand assertions. Historical proof immutable; ordinary integrated CI required. Exact proof/current blob: f0a8e8897cfa8478982885256125d1b89f578521/76c6948cab6a5dd7528834362cd95ff6acef43e3.
- Base b602a08b90405ff374da1388aa3236809a5dae40; exact 25 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 166/313 contabilizados (140 medidos, 26 cero, 147 restantes).


**Reconciliación del inventario (#310).** Comparación de rutas productivas entre b4498113cddc80fe2f2c8f3c9c66fabd16d6724b (313) y 9f0541ad4279441a239f60e9c055879b0babf900 (315), sin eliminaciones. Dos archivos nuevos: `Arquitectura.ServiceDefaults/ResultCounterInitialization.cs` pendiente y `BuildingBlocks/BuildingBlocks.Infrastructure/Jobs/DurableJobTrace.cs` medido en #532. Con este grupo son 165/313 históricos (148 pendientes) y 166/315 actuales (149 pendientes), ambos 52,7%. Las cifras intermedias de seguimiento sobre 313 no se reinterpretan como cobertura global. Se preservan las 53 pruebas históricas previas a este grupo.


### 535 — auth-user-repository

- #535 auth-user-repository: [run 52546245495](https://github.com/sergteje/Arquitectura/actions/runs/52546245495), SHA `404366a006d8ed82bf3169fff2f87adbb3fba650`, job162576604391, ZIP18155003247 844885B SHA256 `35e5d90c76c28c2d9595b44778ab40204d3b2ec347ea0d0b51db8b8fcd60d0d5`, CRC25/25, expires 2027-01-05T14:56:34Z; XML20/20 unique Pass, MTP20/1962, 46.2782407s, 36/37 (97.3%), raw 36K/1S/0NC/0T/0CE/8I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| UserRepository.cs | 36 | 1 | 0 | 0 | 0 | 8 |

- V1 run52545308164 SHA1eb586f9b77a755c2e6e7567c3721e449ba8193f job162573363751 ZIP18154013104 834485B SHA256 efc4c1180502528b58b5d637d82ee4dd59700600c243f779d13306b1b8369620 CRC24/24 12/1954 unique,63.4233710s,2K/11S/24NC/0T/CE/8I=2/37. V2 eight direct Facts, +34 related kills: lookup8, rotation4, revoke/exists6, password verifier/change6, session2, issuance1, consume4, create/start3.
- Residual #185 diagnostic format string retained. Strict mocked connection and command factory, Dapper actual binding/local DataTableReader and synthetic scalar, no SQL execution/network/FS/host. Prior failure/cancellation tests unchanged. No product/dependencies.
- Retired V1 2b2d2dc020954d45e7cdd077b88ad9646120c207 and V2 b4c9ac904dfd040e0186e36c25b3acacf6edac64.
- Base b602a08b90405ff374da1388aa3236809a5dae40; exact 26 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 167/315 actuales contabilizados (141 medidos, 26 cero, 148 restantes), 166/313 del inventario original.


### 536 — weather-repository-boundaries

- #536 weather-repository-boundaries: [run 52546756086](https://github.com/sergteje/Arquitectura/actions/runs/52546756086), SHA `8c1051ee3a038dd59b27650c6f6a35b4dc7142ca`, job162578370385, ZIP18155276828 832129B SHA256 `8d499c6d1cec734b2cf05138c7f3aa31967cf27a6fa2924552bc53f2283651ce`, CRC21/21, expires 2027-01-05T14:59:56Z; XML20/20 unique Pass, MTP20/1968, 58.7221843s, 16/18 (88.89%), raw 16K/2S/0NC/0T/2CE/7I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| WeatherForecastRepository.cs | 16 | 2 | 0 | 0 | 2 | 7 |

- V1 run52545538720 SHA8795350eb1e1cb92cca1861cdd721a048973e7b1 job162574153390 ZIP18155656231 822225B SHA256 1f53e85cea4396da76654ef9f82c0af0685ddb36ad939f8be0504937d10439be CRC21/21,6/1954,57.3826460s,3K/4S/11NC/0T/2CE/7I=3/18. V2 prior6 retained +14 direct cases, 13 related kills (3S+10NC→K), one NC→S logger.
- Residual #67 explicit Open removal (Dapper can open closed connection itself; not universal equivalence), #70 logger text. Procedure/rowversion, multi-result, scalar/status/missing/cancellation; in-memory DataTableReader and SqlParameterCollection, no real SQL/socket/network/host.
- No source/deps changes. V1 retired8edc3b6f703543d976d04108d4768039e1951350; V2 retiredfc13145f29bd4b78e1f5aebf076fceca82a45cbf.
- Shared LabRequestSqlFixture proof f0a8e8897cfa8478982885256125d1b89f578521 differs from integrated additive #524 helper 76c6948cab6a5dd7528834362cd95ff6acef43e3: records OpenAsync token, preserves completed Task and all original AssertCommand assertions. Historical proof immutable; ordinary integrated CI required. Exact proof/current blob: f0a8e8897cfa8478982885256125d1b89f578521/76c6948cab6a5dd7528834362cd95ff6acef43e3.
- Base b602a08b90405ff374da1388aa3236809a5dae40; exact 15 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 168/315 actuales contabilizados (142 medidos, 26 cero, 147 restantes), 167/313 del inventario original.


### 537 — pdf-renderer-boundaries

- #537 pdf-renderer-boundaries: [run 52546508010](https://github.com/sergteje/Arquitectura/actions/runs/52546508010), SHA `dde32563cad7bb2acc6927e89025692df2ed5140`, job162577504058, ZIP18156645210 895986B SHA256 `9d68c7935d035cf1d8d550d933e3f884e7d4dc3025ad21bf1d40df66561b2a55`, CRC21/21, expires 2027-01-05T14:58:30Z; XML27/27 unique Pass, MTP27/1958, 69.4628665s, 70/143 (48.95%), raw 70K/73S/0NC/0T/9CE/16I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| PdfReportRenderer.cs | 70 | 73 | 0 | 0 | 9 | 16 |

- V1 run52545591742 SHAb7ef482db8b8ced3e95f6adc9ebdc4f30ccade7b job162574336872 ZIP18155920656 893206B SHA256 ebdd755b3fd926ae5f23d460525b2077b83dcdd55cbb578ef92ad08ff7a48408 CRC21/21,23/1954,93.9420569s,64K/79S/0NC/T/9CE/16I=64/143. V2 four new direct Facts, six related kills #222/247/258/261/271/344 inclusive numeric/text limits and cancellation before enumeration/render.
- 73 survivors substantive PDF content/layout/labels/format not yet directly validated. Retain all, no semantic equivalence or score globally. Existing QuestPDF native bundled font reads only, output MemoryStream; no filesystem/SQL/host/network or new deps. Separate #541 independent PDF content parser scope not integrated here.
- V1 retired eeec84c0c63b7f8fa1456f5f99eaa7a77968c8bb; V2 retired55014d4d78ad59432466389635be517a98df86df.
- Base b602a08b90405ff374da1388aa3236809a5dae40; exact 10 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 169/315 actuales contabilizados (143 medidos, 26 cero, 146 restantes), 168/313 del inventario original.


### 538 — organization-job-panel-repository

- #538 organization-job-panel-repository: [run 52546688948](https://github.com/sergteje/Arquitectura/actions/runs/52546688948), SHA `a999cd35da4075ce0ac4a97bf1ffcda242ad20c4`, job162578138655, ZIP18154124460 829847B SHA256 `073d74f6a0258115fca6af04af1bee52fdc8cf52ffe239694ab67c5fb4e201a7`, CRC21/21, expires 2027-01-05T14:59:00Z; XML12/12 unique Pass, MTP12/1955, 44.5017573s, 15/17 (88.24%), raw 15K/2S/0NC/0T/3CE/6I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| OrganizationJobPanelRepository.cs | 15 | 2 | 0 | 0 | 3 | 6 |

- V1 run52545961787 SHA0945e03a03dd15a5ed0d3aea2b9c972bd3e80aba job162575618767 ZIP18155855466 828280B SHA256 462a4eba1308ed141f2b2b66848bde3a0eedfa10d7d0dcc338835fb9ab26237b CRC21/21,11/1954,42.6869592s,12K/5S/0NC/T/3CE/6I=12/17. Original11 preserved +1 fact; #64 exact equal totals; #82/#83 typed DATABASE_ERROR+structured warning key/redaction.
- Residual #60/#72 explicit OpenAsync deletion, retain denominator (Dapper can auto-open and observable behavior equal in current fixture; no unjustified implementation assertion). Synthetic Dapper DataSet reader, no SQL/host/network/FS.
- No source/deps change. V1 retired107383ed59501109ad85059c51c788376b8f4d51, V2 retired80f2e3ff48e9f1aa7cd55d378b965af48f828e18.
- Base b602a08b90405ff374da1388aa3236809a5dae40; exact 16 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 170/315 actuales contabilizados (144 medidos, 26 cero, 145 restantes), 169/313 del inventario original.


### 539 — auth-account-recovery-worker

- #539 auth-account-recovery-worker: [run 52548261443](https://github.com/sergteje/Arquitectura/actions/runs/52548261443), SHA `1e22a0d92d234e85260aeac5f8bae7eabc60024c`, job162583522010, ZIP18157280548 850437B SHA256 `0cbc0c4abbaec1e51f4af9b84205c52858652bd08f9f7282ddfd955b8d344b85`, CRC21/21, expires 2027-01-05T15:09:02Z; XML8/8 unique Pass, MTP8/1985, 140.8076902s, 47/61 (77.05%), raw 47K/2S/12NC/0T/2CE/9I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| AccountRecoveryWorker.cs | 47 | 2 | 12 | 0 | 2 | 9 |

- V1 run52547146564 SHA9cde957ad5100a6cf7515a4cd90e06eefea86953 job162579751664 ZIP18155531933 848195B SHA256 68c61331fdc56ac35e73f8e4afb6a766ed3e02484f5090ae7ea6b1f39267361b CRC21/21,6/1983,135.9530551s,37K/10S/14NC/0T/2CE/9I=37/61. V2 two new Facts, 10 kills exact related assertions enable/disable, mock reserved test domain, verification/reset subjects and HTML. Original concrete SMTP theory3 moved byte-identical to sibling AccountRecoverySmtpBoundaryTests; six original mocked cases retained, ordinary9→11, selected8.
- 12 NC deliberately concrete SMTP gate/loopback/recipient variants never run with concrete network; retained in denominator. Two S internal channel options default vs SingleReader. Four mocked DI IEmailSender registrations only, no SMTP real/network/SQL/host/FS. No product/deps.
- V1 retired32bc198b4fa2c94f0f6c88d9e370a40a40981608; V2 retireda78eefa9c93530ab6257a90367b29a69b0bf76db.
- Base 9f0541ad4279441a239f60e9c055879b0babf900; exact 18 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 171/315 actuales contabilizados (145 medidos, 26 cero, 144 restantes), 170/313 del inventario original.


### 540 — lab-request-outbox-delivery

- #540 lab-request-outbox-delivery: [run 52549866772](https://github.com/sergteje/Arquitectura/actions/runs/52549866772), SHA `5191f4e97a09624d9f64ce8b044c5f2910cccd5d`, job162589087585, ZIP18156927092 879742B SHA256 `571e05ac87eef1e630b83ba80b4056b97fceb51b1e214747553b790d375984e3`, CRC21/21, expires 2027-01-05T15:17:00Z; XML23/23 unique Pass, MTP23/1992, 98.4055872s, 73/75 (97.33%), raw 73K/2S/0NC/0T/4CE/13I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| LabRequestOutboxWorker.cs | 44 | 2 | 0 | 0 | 4 | 12 |
| LabRequestLocalReceiptConsumer.cs | 1 | 0 | 0 | 0 | 0 | 0 |
| LabRequestsModuleExtensions.cs | 28 | 0 | 0 | 0 | 0 | 1 |

- V1 run52547756427 SHA0257a96d716e1c38fdcc17e3c045650059c4d9a7 job162581799603 ZIP18154913225 871302B SHA256 f854f4f0ac235c082e4fdc411a2054a6f26caabad8bd985fba948d46184bc20b CRC21/21,14/1983,94.5907019s,43K/32S/0NC/T/4CE/13I=43/75. V2 compile-only failure run52549083732 SHA473bfeddb34f3f0f82bd4fb572be867d807cf44b job162586387801 ZIP18155912829 17916B SHA256 3411a3f440b3bd0ddad834aec1389a38daa09db83f23eaa94a659b31c4715edf CS8506/CS8131 explicit tuple typing resolved V2b; no mutation score.
- V2b 30 related kills: DI descriptors, config, periodic structured warning, batch first failure/trace/privacy. 14 original +9 cases. Residual #335 token cancellation downstream TryResultAsync also guards current fixture, #363 ambient restore no additional observable public contract tested; retain two, no universal equivalence. Mock repositories/receivers/fake clock and composition no IHostedService Start, no SQL/network/FS/host.
- No source/deps. Retired V1 3b7808821cae1caae1595ad4f56a0e3aa24c596e, V2 b4069b6c6fa529e78c25946990923743231c2807, V2b c43efd111df6477f74f545a87899f5f80db702fe.
- Base 9f0541ad4279441a239f60e9c055879b0babf900; exact 16 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 174/315 actuales contabilizados (148 medidos, 26 cero, 141 restantes), 173/313 del inventario original.


### 542 — mediator-diagnostics-boundaries

- #542 mediator-diagnostics-boundaries: [run 52548239313](https://github.com/sergteje/Arquitectura/actions/runs/52548239313), SHA `1d7434164322f566efe6e1052ff44902b0ba74c2`, job162583446503, ZIP18156971207 879449B SHA256 `1be3846dea4dd465f273bd8c17734dd47be9cfe592b88fb1bcc6439403bb5143`, CRC21/21, expires 2027-01-05T15:07:35Z; XML3/3 unique Pass, MTP3/1983, 53.2868988s, 3/3 (100.0%), raw 3K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DiagnosticsBehavior.cs | 3 | 0 | 0 | 0 | 0 | 0 |

- Raw3/3 scope; #9 OperationName and #10 SuppressErrorMessages static initializers empty coveredBy but actual related killedBy (9 all3 span assertions,10 redaction Fact); report raw with caveat, not semantic global100%; #11 block removal coveredBy/killedBy all3. Original4 total Facts unchanged, direct3 selected, host one moved exact body to GeneratedDiagnosticsHostTests sibling in same file.
- Pure ActivityListener/MemoryStream/in-memory DI, no host/exporter/network under isolation, no product/dependency changes. Retired db0bcd4f50de5629bea1a2410621f39f29a9d533.
- Base 9f0541ad4279441a239f60e9c055879b0babf900; exact 15 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 175/315 actuales contabilizados (149 medidos, 26 cero, 140 restantes), 174/313 del inventario original.


### 544 — host-audit-boundaries

- #544 host-audit-boundaries: [run 52550292163](https://github.com/sergteje/Arquitectura/actions/runs/52550292163), SHA `4492a0cd4c7b68a03cc338bf33e11ae8332758bd`, job162590543573, ZIP18157885685 885497B SHA256 `f5358b3f09a5df8d39749f9fabadbec19465b4798eb9dc39b6855a40de71aa58`, CRC21/21, expires 2027-01-05T15:18:53Z; XML18/18 unique Pass, MTP18/2000, 68.802097s, 37/41 (90.24%), raw 37K/4S/0NC/0T/3CE/7I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| AuditTrailMiddleware.cs | 37 | 4 | 0 | 0 | 3 | 7 |

- V1 run52549488968 SHAe914eb87c1eefe4e8a0f82ab212b32cd4e6434aa job162587782164 ZIP18157446479 874827B SHA256 793f3f1e795d5da0c9fd3221d0768fab992320e52e7494cb8bea95e502e0e6af CRC21/21,1/1983,49.8054876s,15K/19S/7NC/0T/3CE/7I=15/41. V2 +17 cases selected, +22 related kills (15S+7NC→K), original pure method exact body and original host two Facts unchanged.
- Residual #490 Stopwatch.Stop not observable stable contract, #501 authType not emitted in logger, #525/526 DTO defaults overwritten; retain four. Structured logger/DefaultHttpContext/route synthetic, no host/SQL/exporter/network. No product/deps. V1 retired24e9acd89ceb013e0304f1b01e26feeb7bbfbb31, V2 retirede2f4d1d94d712aa10bdea7e63a597636f53287ef.
- Base 9f0541ad4279441a239f60e9c055879b0babf900; exact 8 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 176/315 actuales contabilizados (150 medidos, 26 cero, 139 restantes), 175/313 del inventario original.


### 545 — host-notification-jobs

- #545 host-notification-jobs: [run 52550475560](https://github.com/sergteje/Arquitectura/actions/runs/52550475560), SHA `ee8cfe3d135a92edcb9657b6c708f927820ffc9b`, job162591174126, ZIP18156937071 900549B SHA256 `a7f254000ac7e2df13ab67c2ae347d160d78c4d02b5644a93b110ecff23fc296`, CRC25/25, expires 2027-01-05T15:19:18Z; XML23/23 unique Pass, MTP23/1988, 54.7407277s, 64/78 (82.05%), raw 64K/13S/1NC/0T/9CE/20I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| BackgroundJobFailureAlertQueue.cs | 11 | 2 | 0 | 0 | 0 | 6 |
| BackgroundJobJobLifecycleEventQueue.cs | 15 | 2 | 0 | 0 | 0 | 6 |
| SendFailureAlertJob.cs | 8 | 3 | 0 | 0 | 0 | 2 |
| SendJobLifecycleEventJob.cs | 11 | 2 | 0 | 0 | 0 | 2 |
| JobLifecycleNotificationFilter.cs | 19 | 4 | 1 | 0 | 9 | 4 |

- V1 run52549477002 SHA01badf590a08c723a5bd5d4a63d4bf1c3ec0862d job162587742954 ZIP18157385681 895267B SHA256 e63dfd6cfa0110c2ab98e64b5fb443caf6710faf584af38a345e12f0d21c05a7 CRC25/25,18/1983,76.6925265s,46K/29S/3NC/0T/9CE/20I=46/78. V2 +5 cases,18 new kills intended own class (failure queue null/override/time/log, lifecycle time/log/null, send failure info/debug, lifecycle null/info/debug, filter default/null/log).
- Residual 9 log string literals #748/753/771/776/823/839/843/854/858, #799 defensive null pair, #802/#827 attribute inheritance bool, #832 downstream renderer repeats null guard when enabled (not equivalence assertion); NC #817 Job.Type.FullName fallback no natural target. All retained. Pure expression capture/fake clock/dedup/Mock<IEmailSender>, fake JobStorage throws connection access; no actual job server/SQL/host/network/FS.
- No product/deps. V1 retired20fcb1da7ad2faf9642b87db849d1687925f4a30, V2 retired2f8b46dce662da9625e8b0d42d585d2a0cb19542.
- Shared NotificationsTests.cs exact proof c9cbad25cbd369ff1e48d285c751d424c6fe00dd. Integrated blob 943c99c5bc6e903684f03ddafe87e1fdf8635658 preserves every class outside the five selected segments, including #532 LoggingBehaviorAlertTests (13); those five selected class segments are byte-identical to proof. Historical whole-file blobs immutable; ordinary integrated CI required.
- Base 9f0541ad4279441a239f60e9c055879b0babf900; exact 24 scoped witness paths reviewed. Temporary trigger retired forward, branches retained.

Con este scope, total 181/315 actuales contabilizados (155 medidos, 26 cero, 134 restantes), 180/313 del inventario original.


### #541 — revalidación semántica del PDF

- #541 — pdf-renderer-boundaries revalidated: [run 52549557121](https://github.com/sergteje/Arquitectura/actions/runs/52549557121), SHA `5a895593f5a3f09a430476376267f14838a11007`, job162588020030, ZIP18155358689 917383B SHA256 `9f17ab7458ab6323cf95539f10d3c61d0cafe825518a2e87e4476490382864a9`, CRC21/21, XML33/33 unique Pass, MTP33/1993,70.6203748s;143K/0S/NC/T/9CE/16I=143/143. Same single target, not double counted, #537 historical preserved.

- Supersedes #537 scoped snapshot dde32563cad7bb2acc6927e89025692df2ed5140 (run52546508010, ZIP18156645210 SHA256 9d68c7935d035cf1d8d550d933e3f884e7d4dc3025ad21bf1d40df66561b2a55, 27 unique Pass,70K/73S/9CE/16I=70/143). Historical snapshot and source exact preserved; no second ledger row.
- V2 actual independent parsed output (PdfPig) 33 selected cases, six new semantic cases across four methods (two theories and two Facts) verify real content/totals across supported languages, pages and formatting. Same 143 valid mutant identities and denominator (168 gross including 9 compile-invalid and 16 ignored), all73 prior S now K solely attributed to related Render_Actual semantic tests; all70 old K unchanged. 143/143 is scoped only, no global score.
- V1 compile-only xUnit2013 SHA992b0f63beca3954879f4eac53c982fbbea9ed95 run52549048403 job162586261991 ZIP18156926258 17914B SHA256 b88780da0b2a362013ad09425d2d9ff1b99d6927ee7b11e9cbbeb7c329daf137 CRC15/15 expires2027-01-05T15:11:12Z, no score; retired d46248fb0216b2b3900291cb5210285a29c45439. V2 retired2beab1be25124a902aad27ba6e957ec0f67d666d, temporary trigger retired, branches retained.
- New audited test-only PdfPig0.1.16 Apache-2.0 PrivateAssets=all, CPM; no product/runtime dependency. Exact native test lock SDK11.0.101: net11.0 graph175→176, only PdfPig direct node, no transitives, every other node deep-equal. Test lock SHA256 cf7bccb3678e6f5e157084ed218479a203dd158af6eace2bfe387f7d1b14d5bb Git9e79e9fc80b4687e749462ff2734ed24f552aa39; product Host/AppHost/Pilot locks exact unchanged. Proof native lock cf342e6a82249f4f18fcc0b43f765592d50dfff7 run52548679010 job artifact18157170046 18180B SHA256 7525fee810081f89f40a0fe350ff9e3b29ff496224b307a87c3584a9cb8b8405 CRC12/12 expires2027-01-05T15:08:14Z. SDK locked restore, strict NU1900–5, exact advisory snapshots Dec24/29 no PdfPig advisories. V1/V2 lock proof failed only distinction archive vs signed canonical content hash; no tests before V3 exact acceptance. Retired5bb8bcd344e76dd6a21684e144d99fbd936e7dc5.
- Native .nupkg archive SHA256 d67171846ea8c28f50359137065fec4514266d7a32b23eae6c5f2ebed8ffcfc4, official catalog archive SHA512 clPAR660u7oGMGO0+I4JAq3olrsbIcKO2m3JtAuOow+IbS62Pyfh00GFnG10Ngl2nizTS5+DsCSlndW6sLvNBQ==; signed canonical content SHA512 qQcbsNMYVY+K5ELptax2S8thNMk0+rSQq3H/KdYj3LLcko8yTCz8y5KIvsKxIyAuTN0ZYNnfsZkM+0EvxTwHVA== exactly SDK lock (distinct). Official repo signing fingerprint 1f4b311d9acc115c8dc8018b5a49e00fce6da8e2855f9f014ca6f34570bc482d, net9 7 managed runtime/compile assets, no dependencies/native/tools. No private credentials or product changes.
- Proof base9f0541ad4279441a239f60e9c055879b0babf900; exact all10 scope witness files, source/test and native package locks verified on candidate; only strict test count 27→33, fixed selector/config unchanged. Existing QuestPDF native bundled font reads, MemoryStream only; no external network/SQL/host. The previous historical scopes remain exact proof snapshots on their earlier graph; no retrospective rerun claimed.

Inventario sin cambio: 181/315 actuales (155 medidos,26 cero,134 pendientes),180/313 originales. 70 snapshots, incluida evidencia histórica de #537.


### 547 — contract-validation-composition

- #547 contract-validation-composition: [run 52552783398](https://github.com/sergteje/Arquitectura/actions/runs/52552783398), SHA `c5380c7a39fd993bcbe004a74f620f27e04a29cd`, job162599234700, ZIP18156289343 884177B SHA256 `20d71656c48fdb67633d4e5336bcac055e6adec001855430e366bb8759b4ee7d`, CRC21/21, expires 2027-01-05T15:31:35Z; XML7/7 unique Pass, MTP7/1986, 52.7545438s, 9/12 (75.0%), raw 9K/3S/0NC/0T/0CE/4I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| ContractValidationServiceCollectionExtensions.cs | 9 | 3 | 0 | 0 | 0 | 4 |

- V1 raw 3K/3S/6NC/4I (strict4); V2b 9K/3S/0NC/4I (strict7). Three related direct contract cases added; all residuals retained. Historical V1 source 583f3f8b1a25ce1241b4a1f6c850daaf8bc78369 and ZIP SHA256 e4eb172db9b5c7fdd27e83b5c3a502f5732efdf162f1c1606af438cac28da30d, CRC21.
- Exact 15 witness paths checked against prospective #541 stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 182/315 actuales contabilizados (156 medidos, 26 cero, 0 solo inválidos, 133 restantes), 181/313 del inventario original.


### 548 — mediator-sender-composition

- #548 mediator-sender-composition: [run 52552499029](https://github.com/sergteje/Arquitectura/actions/runs/52552499029), SHA `683c795aca6f3085e28817d2658e175683e4d6e6`, job162598216363, ZIP18159120284 881859B SHA256 `b8bedf624fda4cabc083d0dea67d2950584bb8b193d81a687d8c7decfeb55e5e`, CRC21/21, expires 2027-01-05T15:30:22Z; XML5/5 unique Pass, MTP5/1988, 62.3326268s, 2/3 (66.67%), raw 2K/1S/0NC/0T/0CE/2I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| Sender.cs | 1 | 1 | 0 | 0 | 0 | 1 |
| MediatorServiceCollectionExtensions.cs | 1 | 0 | 0 | 0 | 0 | 1 |

- Five direct tests, first measured baseline for this exact sender/DI composition scope. One surviving mutant retained.
- Exact 12 witness paths checked against prospective #541 stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 184/315 actuales contabilizados (158 medidos, 26 cero, 0 solo inválidos, 131 restantes), 183/313 del inventario original.


### 549 — mediator-request-contracts

- #549 mediator-request-contracts: [run 52553331678](https://github.com/sergteje/Arquitectura/actions/runs/52553331678), SHA `734625b4b2bcebb282c91b81a16ed0a1d8be86a9`, job162601122460, ZIP18158746193 841166B SHA256 `93ae16588eb38faa01b655aaa4edc94535522c656ab7083fca5c0f75f7b5f714`, CRC22/22, expires 2027-01-05T15:34:39Z; XML11/11 unique Pass, MTP11/1984, 54.7837294s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| IRequest.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IRequestHandler.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IPipelineBehavior.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| ISender.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| RequestError.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| ResultRequestExtensions.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| Unit.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| PipelineMarkers.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Eight reported source files each have an empty mutant array; declarations and contract projections, not a mutation score. Existing ten tests plus a new default/override marker contract test.
- Exact 19 witness paths checked against prospective #541 stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 192/315 actuales contabilizados (158 medidos, 34 cero, 0 solo inválidos, 123 restantes), 191/313 del inventario original.


### 550 — organization-context-contracts

- #550 organization-context-contracts: [run 52554045437](https://github.com/sergteje/Arquitectura/actions/runs/52554045437), SHA `f5dc64053dadbcf404d58560634f8365afddcd00`, job162603606028, ZIP18159240718 842640B SHA256 `b56d9becddc4b57ee5c14efafca071e393434c8472ead23dd2acf726e6e12f8b`, CRC21/21, expires 2027-01-05T15:37:53Z; XML10/10 unique Pass, MTP10/1983, 42.4183053s, 1/1 (100.0%), raw 1K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| OrganizationQueryHandlers.cs | 1 | 0 | 0 | 0 | 0 | 0 |
| OrganizationQueries.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IOrganizationRepository.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- One valid handler mutant killed; two exact files generated zero mutants. Ten existing isolated contract tests, no changes to selected test class.
- Exact 20 witness paths checked against prospective #541 stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 195/315 actuales contabilizados (159 medidos, 36 cero, 0 solo inválidos, 120 restantes), 194/313 del inventario original.


### 551 — job-scheduling-abstraction-contracts

- #551 job-scheduling-abstraction-contracts: [run 52554262622](https://github.com/sergteje/Arquitectura/actions/runs/52554262622), SHA `f43cde48f72187290e6d71c155e00f29bc2d39fc`, job162604371950, ZIP18157872721 840187B SHA256 `5769786624ea398710c4f3155bc506af4f5a39f96a87f492221675ffc2e49f93`, CRC22/22, expires 2027-01-05T15:38:58Z; XML15/15 unique Pass, MTP15/1985, 38.324525s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| BackgroundJobEventExcludedAttribute.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| BackgroundJobRetryAttribute.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| DisableConcurrentJobExecutionAttribute.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IBackgroundJobQueue.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IRecurringJobScheduler.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Five exact files generated zero mutants. Existing scheduling tests plus two direct attribute default/usage cases.
- Exact 19 witness paths checked against prospective #541 stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 200/315 actuales contabilizados (159 medidos, 41 cero, 0 solo inválidos, 115 restantes), 199/313 del inventario original.


### 552 — shared-error-factory-contracts

- #552 shared-error-factory-contracts: [run 52554946882](https://github.com/sergteje/Arquitectura/actions/runs/52554946882), SHA `1004b82171c03a4dc716edd55dcaa4f701a99b3e`, job162606788223, ZIP18159696405 841679B SHA256 `1dc6d06c87826e5f771f110c5a11d8298fd33bdc79063ac085560494b13718af`, CRC21/21, expires 2027-01-05T15:42:41Z; XML5/5 unique Pass, MTP5/1988, 38.0784483s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| CommonErrors.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| DocumentFileErrors.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| ImportErrors.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| PdfReportErrors.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| ScaledNumberErrors.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Five exact files generated zero mutants. Five direct tests of 34 generated public error-factory contracts.
- Exact 11 witness paths checked against prospective #541 stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 205/315 actuales contabilizados (159 medidos, 46 cero, 0 solo inválidos, 110 restantes), 204/313 del inventario original.


### 553 — datatable-wire-defaults

- #553 datatable-wire-defaults: [run 52555939480](https://github.com/sergteje/Arquitectura/actions/runs/52555939480), SHA `814a9e1374868affcfad7f96603ea0f0eee00e7f`, job162610256021, ZIP18159248510 915539B SHA256 `ccdd9bccd81b73a5a7c60e57d51113e1a46a1fbbb16a58dfb6542669912f135a`, CRC24/24, expires 2027-01-05T15:48:14Z; XML105/105 unique Pass, MTP105/1986, 50.8603398s, 9/9 (100.0%), raw 9K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DataTableQueryDtos.cs | 5 | 0 | 0 | 0 | 0 | 0 |
| DataTablePreferencesDtos.cs | 3 | 0 | 0 | 0 | 0 | 0 |
| DataTableViewDtos.cs | 1 | 0 | 0 | 0 | 0 | 0 |

- V1 raw 0K/9S, strict102 (source bf072aeadccbb48400f4eb5cfc3f247e0fdedb46, ZIP SHA256 1069605e20ee08134ba6a7f3960c1ea0402d4a3dee0d07b611a54a397c149cf0 CRC23). V2 9K/0S, strict105; three new direct JSON default cases. All nine valid mutations killed in the exact scope.
- Exact 30 witness paths checked against prospective #541 stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 208/315 actuales contabilizados (162 medidos, 46 cero, 0 solo inválidos, 107 restantes), 207/313 del inventario original.


### 554 — document-metadata-policy

- #554 document-metadata-policy: [run 52556446714](https://github.com/sergteje/Arquitectura/actions/runs/52556446714), SHA `6eaca6c4da96909490e54312ddf404b1fe070b19`, job162612046696, ZIP18159526754 864321B SHA256 `eae081d5d6a97ac7d7b66cc60dcb92733ac87f3c6f93a9f6884f7bc9b3794ea7`, CRC21/21, expires 2027-01-05T15:50:55Z; XML18/18 unique Pass, MTP18/2033, 48.4554242s, 48/50 (96.0%), raw 48K/2S/0NC/0T/7CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| IPrivateDocumentFileStore.cs | 48 | 2 | 0 | 0 | 7 | 0 |

- Twelve original theory rows moved to isolated metadata policy class, six new direct cases; remaining ordinary storage tests retained. Two residual mutants remain in the denominator; seven compile-invalid excluded.
- Exact 9 witness paths checked against prospective #541 stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 209/315 actuales contabilizados (163 medidos, 46 cero, 0 solo inválidos, 106 restantes), 208/313 del inventario original.


### 556 — identity-access-abstractions

- #556 identity-access-abstractions: [run 52557317615](https://github.com/sergteje/Arquitectura/actions/runs/52557317615), SHA `4d47f135492f883c46821a63d39c3c1b7d2f71b3`, job162615091122, ZIP18158149377 870900B SHA256 `900c52022a41bc8c6ac6f49561190bf172e1d39de74abd913ecd4968e3a86f1f`, CRC23/23, expires 2027-01-05T15:55:42Z; XML42/42 unique Pass, MTP42/2029, 47.0553858s, 15/15 (100.0%), raw 15K/0S/0NC/0T/4CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| ICurrentUser.cs | 0 | 0 | 0 | 0 | 3 | 0 |
| IOrganizationAccess.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IOrganizationPermissionAccess.cs | 15 | 0 | 0 | 0 | 1 | 0 |

- ICurrentUser has three compile-invalid mutations and no valid denominator: compile-only, not zero-generated. IOrganizationAccess generated zero; IOrganizationPermissionAccess has 15 valid killed and one compile-invalid. Two direct public result/catalog cases plus 40 existing contract tests.
- Exact 16 witness paths checked against prospective #541 stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 212/315 actuales contabilizados (164 medidos, 47 cero, 1 solo inválidos, 103 restantes), 211/313 del inventario original.


### 557 — datatable-definition-provider-contracts

- #557 datatable-definition-provider-contracts: [run 52557614712](https://github.com/sergteje/Arquitectura/actions/runs/52557614712), SHA `55b9b33472581da72cc31b3257c4cb0b8ebbfe03`, job162616127342, ZIP18160038428 901906B SHA256 `66280a4b7125bc064783ebcecef1b3ecc1b0b0826db281ab4b2baadcc2424684`, CRC23/23, expires 2027-01-05T15:57:00Z; XML38/38 unique Pass, MTP38/2027, 41.0552504s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DataTableDefinitionDtos.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| DataTableLimits.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IGridDataProvider.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IGridDataProviderRegistry.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Four exact files generated zero mutants; 38 existing isolated definition/provider contract test cases.
- Exact 41 witness paths checked against prospective #541 stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 216/315 actuales contabilizados (164 medidos, 51 cero, 1 solo inválidos, 99 restantes), 215/313 del inventario original.


### 558 — authorized-document-read-contracts

- #558 authorized-document-read-contracts: [run 52558094436](https://github.com/sergteje/Arquitectura/actions/runs/52558094436), SHA `cede336b4992d1789772dea4ae5d193bfb11454e`, job162617808900, ZIP18160915949 855172B SHA256 `fef39ef8c785a6470ce1348f92d1a84717706cc97877bbdf82f74d16243fd90f`, CRC22/22, expires 2027-01-05T16:00:04Z; XML14/14 unique Pass, MTP14/2027, 57.8055823s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| IAuthorizedDocumentReader.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IAuthorizedLabRequestReportReader.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Two exact files generated zero mutants; 14 existing isolated document/report reader contract test cases.
- Exact 19 witness paths checked against prospective #541 stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 218/315 actuales contabilizados (164 medidos, 53 cero, 1 solo inválidos, 97 restantes), 217/313 del inventario original.


### 546 — datatable-export-worker-execution

- #546 datatable-export-worker-execution: [run 52558733697](https://github.com/sergteje/Arquitectura/actions/runs/52558733697), SHA `c2fcca18ebb16009713ed365fcddb6dfd00c8cb8`, job162619993403, ZIP18160502028 1016584B SHA256 `d91eb353e63c3582270d36c271b6b8e129375bf6cee30d149c1aa4231c44097a`, CRC24/24, expires 2027-01-05T16:04:43Z; XML86/86 unique Pass, MTP86/2047, 134.6010628s, 303/384 (78.91%), raw 303K/64S/17NC/0T/60CE/24I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DataTableExportJob.cs | 303 | 64 | 17 | 0 | 60 | 24 |

- V3 exact 303K/64S/17NC/0T/60CE/24I =303/384 (78.91%), V1 historical 53/384. Four existing isolated worker test methods/classes extracted without changing their original bodies; 20 direct memory execution tests added. 64 survivors and 17 no-coverage remain in denominator; 60 compile-invalid and 24 ignored excluded. Existing contract test class blobs/strict selectors unchanged; prior whole-file historical witnesses remain immutable. No real host, network, SQL or external file storage.
- Exact 42 witness paths checked against prospective first sixth-batch stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays and the explicitly described #560 sibling-class drift. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 219/315 actuales contabilizados (165 medidos, 53 cero, 1 solo inválidos, 96 restantes), 218/313 del inventario original.


### 559 — datatable-export-port-contracts

- #559 datatable-export-port-contracts: [run 52558629019](https://github.com/sergteje/Arquitectura/actions/runs/52558629019), SHA `1ba5da449a7edbcc807ffc303e6deea98ca8b545`, job162619652314, ZIP18160598187 911421B SHA256 `39e9e1d7f7f524c108ef7892f3fb9722010666dd2d7d0cc485b3a92dea42f799`, CRC22/22, expires 2027-01-05T16:03:03Z; XML73/73 unique Pass, MTP73/2027, 55.0383756s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DataTableErrors.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| ExportModels.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IDataTableRepository.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IExportFileStorage.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IExportJobQueue.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Five exact port/contract files generated zero mutants. Existing DataTableExportContractTests57 and LabRequestScopedExportContractTests16 byte-identical across #546 and #559. No score for declarations.
- Exact 50 witness paths checked against prospective first sixth-batch stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays and the explicitly described #560 sibling-class drift. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 224/315 actuales contabilizados (165 medidos, 58 cero, 1 solo inválidos, 91 restantes), 223/313 del inventario original.


### 560 — notification-event-contracts

- #560 notification-event-contracts: [run 52558977877](https://github.com/sergteje/Arquitectura/actions/runs/52558977877), SHA `899ea77390ec16fd9544d53d85a57460936051f0`, job162620844074, ZIP18160921521 858839B SHA256 `2204ffac608700dbaa10cbff3abe7c2fff96df8c5289f4d900ffb056a6361202`, CRC23/23, expires 2027-01-05T16:04:44Z; XML21/21 unique Pass, MTP21/2027, 51.6646866s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| LabRequestOutboxEvent.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| FailureAlert.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| JobLifecycleEvent.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Three exact event contract files generated zero mutants. Selected EmailTemplateRendererTests and JobLifecycleEmailTests class bodies exact to proof; historical whole-file NotificationsTests blob a598ac7f9ca65c43cffa8a534cc1c99716660a19, integrated943c99c5bc6e903684f03ddafe87e1fdf8635658 preserves selected classes; five unrelated #545 class edits only. Historical proof retained, no retrospective rerun.
- Exact 17 witness paths checked against prospective first sixth-batch stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays and the explicitly described #560 sibling-class drift. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 227/315 actuales contabilizados (165 medidos, 61 cero, 1 solo inválidos, 88 restantes), 226/313 del inventario original.


### 561 — documents-output-contracts

- #561 documents-output-contracts: [run 52559759581](https://github.com/sergteje/Arquitectura/actions/runs/52559759581), SHA `a353bb660e8b3007fe16587224ae59aa335c1346`, job162623558781, ZIP18161450907 852967B SHA256 `b1625639aec6711cc9140ff3b542e48ceeaf6ca19154ce3f34ce5033e9231b86`, CRC22/22, expires 2027-01-05T16:08:18Z; XML20/20 unique Pass, MTP20/2027, 37.6778899s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DocumentContracts.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| PdfReportJobContracts.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| DocumentErrors.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IDocumentRepository.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IPdfReportJobRepository.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Five exact output contract and port files generated zero mutants; existing 20 isolated cases.
- Exact 25 witness paths checked against prospective first sixth-batch stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays and the explicitly described #560 sibling-class drift. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 232/315 actuales contabilizados (165 medidos, 66 cero, 1 solo inválidos, 83 restantes), 231/313 del inventario original.


### 562 — persistence-cache-port-contracts

- #562 persistence-cache-port-contracts: [run 52559806743](https://github.com/sergteje/Arquitectura/actions/runs/52559806743), SHA `2d8017151f138f9e55d6e2270c90d501f3ada347`, job162623730099, ZIP18161236316 865823B SHA256 `e5161c8d0beab6ee03ec4a366be55eb38c932bf1fa42db8053f16dea6eae3ed6`, CRC25/25, expires 2027-01-05T16:08:41Z; XML25/25 unique Pass, MTP25/2028, 50.4484889s, 2/2 (100.0%), raw 2K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| IDistributedCacheService.cs | 1 | 0 | 0 | 0 | 0 | 0 |
| IDbConnectionFactory.cs | 1 | 0 | 0 | 0 | 0 | 0 |

- Two valid mutations killed in two port files. One new direct options case, 24 existing pure tests. No real Redis/SQL/network.
- Exact 18 witness paths checked against prospective first sixth-batch stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays and the explicitly described #560 sibling-class drift. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 234/315 actuales contabilizados (167 medidos, 66 cero, 1 solo inválidos, 81 restantes), 233/313 del inventario original.


### 563 — host-correlation-middleware

- #563 host-correlation-middleware: [run 52560341007](https://github.com/sergteje/Arquitectura/actions/runs/52560341007), SHA `8f4f9d3f662a780f160d403e29b10d765de6d81b`, job162625619580, ZIP18162326105 891462B SHA256 `579dbb3be0082a12d17939b7ef1bf3dee602a3b840fc98444c866e7b447183b2`, CRC21/21, expires 2027-01-05T16:11:28Z; XML6/6 unique Pass, MTP6/2033, 46.3184242s, 11/11 (100.0%), raw 11K/0S/0NC/0T/2CE/3I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| CorrelationIdMiddleware.cs | 11 | 0 | 0 | 0 | 2 | 3 |

- Eleven valid killed, two compile-invalid and three ignored in exact scope. Outside scope Program.cs ignored excluded. Six direct local context cases, no real host.
- Exact 7 witness paths checked against prospective first sixth-batch stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays and the explicitly described #560 sibling-class drift. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 235/315 actuales contabilizados (168 medidos, 66 cero, 1 solo inválidos, 80 restantes), 234/313 del inventario original.


### 564 — document-scope-capability-contracts

- #564 document-scope-capability-contracts: [run 52560561792](https://github.com/sergteje/Arquitectura/actions/runs/52560561792), SHA `40da14995ee4abedd082d3719e2a0fdfe6120530`, job162626373244, ZIP18161536377 854442B SHA256 `9b756280bdc0c6490c2d2ba57d94bf29bfe4c38d7416e9b5636f1a7d6422dcc5`, CRC22/22, expires 2027-01-05T16:12:44Z; XML13/13 unique Pass, MTP13/2028, 50.2908976s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| IDocumentTraceScope.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IPdfReportJobScope.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Two exact capability interface files generated zero mutants. New direct one case plus existing 12 pure repository cases; no score.
- Exact 18 witness paths checked against prospective first sixth-batch stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays and the explicitly described #560 sibling-class drift. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 237/315 actuales contabilizados (168 medidos, 68 cero, 1 solo inválidos, 78 restantes), 236/313 del inventario original.


### 565 — weather-wire-cache-contracts

- #565 weather-wire-cache-contracts: [run 52561339582](https://github.com/sergteje/Arquitectura/actions/runs/52561339582), SHA `7ed7969b72b83fb4fab8e5ab500fa12e233bab46`, job162629091415, ZIP18162591313 859005B SHA256 `98ce9906469fb39b28ff6014ee72b51b11c7025c80371bd9e54deb44269651ba`, CRC23/23, expires 2027-01-05T16:16:38Z; XML22/22 unique Pass, MTP22/2029, 41.4657387s, 7/7 (100.0%), raw 7K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| WeatherCommands.cs | 2 | 0 | 0 | 0 | 0 | 0 |
| WeatherDtos.cs | 5 | 0 | 0 | 0 | 0 | 0 |
| WeatherQueries.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| WeatherErrors.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IWeatherForecastRepository.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- V1 raw5K/2S, strict20; V2 7K/0S, strict22. Two new direct JSON/default cases; two measured files and three zero-generated declarations. Final proof tip updates temporary workflow only; exact accepted standalone test integrated.
- Exact 16 witness paths checked against prospective first sixth-batch stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays and the explicitly described #560 sibling-class drift. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 242/315 actuales contabilizados (170 medidos, 71 cero, 1 solo inválidos, 73 restantes), 241/313 del inventario original.


### 566 — organization-settings-series-contracts

- #566 organization-settings-series-contracts: [run 52560850534](https://github.com/sergteje/Arquitectura/actions/runs/52560850534), SHA `c250f41686ba5149543c89a4c9a9805db3242cfc`, job162627382030, ZIP18162900066 861343B SHA256 `093f89483bd0b81bbc9bdaf907b1ac4af508ee063b26476c424ae29491015f07`, CRC22/22, expires 2027-01-05T16:14:08Z; XML28/28 unique Pass, MTP28/2027, 40.1979842s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| OrganizationSettingsContracts.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| DocumentSeriesContracts.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| OrganizationSettingsErrors.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| DocumentSeriesErrors.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IOrganizationSettingsRepository.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IDocumentSeriesRepository.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Six exact organizational settings/series declarative contracts and ports generated zero mutants; existing 28 isolated tests.
- Exact 23 witness paths checked against prospective first sixth-batch stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays and the explicitly described #560 sibling-class drift. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 248/315 actuales contabilizados (170 medidos, 77 cero, 1 solo inválidos, 67 restantes), 247/313 del inventario original.


### 568 — labrequest-lifecycle-contracts

- #568 labrequest-lifecycle-contracts: [run 52561462484](https://github.com/sergteje/Arquitectura/actions/runs/52561462484), SHA `18c5fb029099f807755c9727cadaa44f65e299c9`, job162629497729, ZIP18162340815 868079B SHA256 `ffd373f7261e9ed26ce1e0485ee849578697e450405655e46e720d0c8829eb4e`, CRC23/23, expires 2027-01-05T16:17:48Z; XML30/30 unique Pass, MTP30/2027, 51.0385868s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| LabRequestSubmitContracts.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| LabRequestTransitionContracts.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| LabRequestAuditContracts.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| ILabRequestSubmissionRepository.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| ILabRequestTransitionRepository.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Five exact lifecycle contract and port files generated zero mutants; existing 30 isolated cases.
- Exact 21 witness paths checked against prospective first sixth-batch stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays and the explicitly described #560 sibling-class drift. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 253/315 actuales contabilizados (170 medidos, 82 cero, 1 solo inválidos, 62 restantes), 252/313 del inventario original.


### 567 — documents-composition-scope

- #567 documents-composition-scope: [run 52619404839](https://github.com/sergteje/Arquitectura/actions/runs/52619404839), SHA `1068f4c08910373430e7d7a38d2f48a0bd05b696`, job162829762072, ZIP18185502816 860828B SHA256 `bc0490ddb15dbda1a4f6b424bec652f492db0d14c141564e1d2cf16dde651c28`, CRC21/21, expires 2027-01-05T21:41:25Z; XML6/6 unique Pass, MTP6/2033, 65.7111472s, 25/25 (100.0%), raw 25K/0S/0NC/0T/0CE/2I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| DocumentsModuleExtensions.cs | 25 | 0 | 0 | 0 | 0 | 2 |
| PdfReportJobScope.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| DocumentTraceScope.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Preliminary V1 run52561525370 failed before a valid report (ZIP18160528426 17918B SHA256 ff47925b7894d410b750207fc1f108537474c025c4b876761a447c763f269a87; no score). Accepted proof run52619404839 strict6: 25K/2I in composition and two zero-generated scope declarations. Six direct local descriptor/scope cases, no host/SQL/network or external renderer. Final accepted test extracted from exact proof head; workflow excluded.
- Exact 28 witness paths checked against prospective first sixth-batch stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays and the explicitly described #560 sibling-class drift. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 256/315 actuales contabilizados (171 medidos, 84 cero, 1 solo inválidos, 59 restantes), 255/313 del inventario original.


### 534 — global-exception-handler-rfc9457

- #534 global-exception-handler-rfc9457: [run 52561702538](https://github.com/sergteje/Arquitectura/actions/runs/52561702538), SHA `a5bcfc94ec74868a2f8851d717ee83d934f9d9aa`, job162630330579, ZIP18162421146 895585B SHA256 `a3d58d89cc966918a9d3b5818a5369ffcc2b517ab09ff180cbb9d9f341464a59`, CRC21/21, expires 2027-01-05T16:19:15Z; XML11/11 unique Pass, MTP11/2027, 64.1722279s, 35/39 (89.74%), raw 35K/2S/2NC/0T/4CE/4I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| GlobalExceptionHandler.cs | 35 | 2 | 2 | 0 | 4 | 4 |

- Same existing ledger target as #530; corrected RFC9457 product change already merged in #555, no new product/test changes in this revalidation. Old grouped snapshot 33K/8S/2NC/0T/4CE/4I =33/43 remains historical and unchanged. Corrected exact source proof 35K/2S/2NC/0T/4CE/4I =35/39 (89.74%), denominator changed, no same-mutant or equivalence claim. Single-file strict11 scope is separate reproducible selector; old grouped scope/other rows remain unchanged. No new target counted.
- Exact 8 witness paths checked against prospective first sixth-batch stage: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays and the explicitly described #560 sibling-class drift. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 256/315 actuales contabilizados (171 medidos, 84 cero, 1 solo inválidos, 59 restantes), 255/313 del inventario original.


### 569 — organization-work-context-records

- #569 organization-work-context-records: [run 52621172512](https://github.com/sergteje/Arquitectura/actions/runs/52621172512), SHA `3b4819bf1b690b4721416691431c5df6ca0c58e2`, job162835801681, ZIP18187656682 856105B SHA256 `af259c29d75dbd4246947f1fd8320c175a9e1e5896a67f321b8ba8a5b7e9c5b4`, CRC21/21, expires 2027-01-05T21:51:55Z; XML3/3 unique Pass, MTP3/2030, 58.9754533s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| WorkContextContracts.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IWorkContextRepository.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Narrowed declaration-only record scope; three new direct record contract tests selected, not the previously proposed mixed WorkContextTests11 selector. Two exact files generated zero mutants; no service, policy or runtime authorization behavior invoked.
- Exact 10 witness paths checked against prospective #541 and carried unchanged through earlier staged overlays: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 258/315 actuales contabilizados (171 medidos, 86 cero, 1 solo inválidos, 57 restantes), 257/313 del inventario original.


### 571 — weather-composition-registration

- #571 weather-composition-registration: [run 52620071147](https://github.com/sergteje/Arquitectura/actions/runs/52620071147), SHA `882eb74369c304f2d05816ef8e58304faabca1b5`, job162832045081, ZIP18186462202 851574B SHA256 `ee7de15b971a9afe7c5347a1fed99a419aa1de4682cfcde341934f96a89d1db1`, CRC21/21, expires 2027-01-05T21:45:24Z; XML7/7 unique Pass, MTP7/2034, 58.7568274s, 9/10 (90.0%), raw 9K/1S/0NC/0T/0CE/2I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| WeatherModuleExtensions.cs | 9 | 1 | 0 | 0 | 0 | 2 |

- One composition file, 9K/1S/0NC/0T/0CE/2I =9/10. Seven new local descriptor contract tests; the remaining guard mutation is a candidate for equivalent observable behavior, but retained in denominator. No product/dependency changes, host, network or real persistence.
- Exact 19 witness paths checked against prospective #541 and carried unchanged through earlier staged overlays: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 259/315 actuales contabilizados (172 medidos, 86 cero, 1 solo inválidos, 56 restantes), 258/313 del inventario original.


### 572 — notification-noop-contracts

- #572 notification-noop-contracts: [run 52620363394](https://github.com/sergteje/Arquitectura/actions/runs/52620363394), SHA `d375a466043715528aabc32642896c4e7c0d4f05`, job162833040985, ZIP18187620816 888081B SHA256 `1ff46f588c077cc25826e3fdb6692603fe1014cddd1a9d6d5135c0f982834744`, CRC21/21, expires 2027-01-05T21:47:19Z; XML3/3 unique Pass, MTP3/2030, 68.8456805s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| NullFailureAlertQueue.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| NullJobLifecycleEventQueue.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| IEmailSender.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Three exact notification no-op/contract files generated zero mutants; three direct new no-op contract tests. No real mail/network.
- Exact 12 witness paths checked against prospective #541 and carried unchanged through earlier staged overlays: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 262/315 actuales contabilizados (172 medidos, 89 cero, 1 solo inválidos, 53 restantes), 261/313 del inventario original.


### 573 — document-infrastructure-data-contracts

- #573 document-infrastructure-data-contracts: [run 52620105556](https://github.com/sergteje/Arquitectura/actions/runs/52620105556), SHA `6954f4579bd9a5ed55ca412c93036b0ab0aefe92`, job162832160527, ZIP18187655457 888478B SHA256 `0fccf6f05e6dd181755d5ff6b3b54c56aeaac4fdea8ee79784e51f0d23a20c27`, CRC21/21, expires 2027-01-05T21:45:13Z; XML4/4 unique Pass, MTP4/2031, 51.4474968s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| PdfReport.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| PrivateDocumentStorageOptions.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Two exact document infrastructure data declarations generated zero mutants; four direct new data contract cases. No actual storage or renderer.
- Exact 8 witness paths checked against prospective #541 and carried unchanged through earlier staged overlays: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 264/315 actuales contabilizados (172 medidos, 91 cero, 1 solo inválidos, 51 restantes), 263/313 del inventario original.


### 574 — labrequest-record-contracts

- #574 labrequest-record-contracts: [run 52620397468](https://github.com/sergteje/Arquitectura/actions/runs/52620397468), SHA `5600fcdc03b46f59c0c19f18b0a3ec0b9193b41f`, job162833158845, ZIP18186349379 861523B SHA256 `ef0c52c93622ea476718d205e0bb32ffab69ce8e2b874aa4cc6366e1ae098e89`, CRC21/21, expires 2027-01-05T21:47:04Z; XML5/5 unique Pass, MTP5/2032, 47.1725967s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| LabRequestContracts.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| LabRequestTraceContracts.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Two exact request record declarations generated zero mutants; five standalone new record contract cases. Final proof tip changes temporary workflow only.
- Exact 11 witness paths checked against prospective #541 and carried unchanged through earlier staged overlays: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 266/315 actuales contabilizados (172 medidos, 93 cero, 1 solo inválidos, 49 restantes), 265/313 del inventario original.


### 575 — labrequest-error-factory-contracts

- #575 labrequest-error-factory-contracts: [run 52621202355](https://github.com/sergteje/Arquitectura/actions/runs/52621202355), SHA `84cba67857ab46d746235f0d1bb0d00c93580a78`, job162835916620, ZIP18186793949 857347B SHA256 `b318169458369948c9ca2e675593bda90f5be536d59024b7616c5260b2847005`, CRC21/21, expires 2027-01-05T21:51:47Z; XML2/2 unique Pass, MTP2/2029, 41.6350921s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| LabCustomFieldErrors.cs | 0 | 0 | 0 | 0 | 0 | 0 |
| LabRequestOutboxErrors.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- Two exact error factory declarations generated zero mutants; two new direct contract cases verify eight generated factory contracts. No runtime service invocation.
- Exact 8 witness paths checked against prospective #541 and carried unchanged through earlier staged overlays: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 268/315 actuales contabilizados (172 medidos, 95 cero, 1 solo inválidos, 47 restantes), 267/313 del inventario original.


### 576 — notification-wire-record-contracts

- #576 notification-wire-record-contracts: [run 52622020872](https://github.com/sergteje/Arquitectura/actions/runs/52622020872), SHA `5d960a375f19ce31f33c1d166c46b68a0b39864a`, job162838673796, ZIP18186878035 846457B SHA256 `809f15ce4e38b367a192d23cb0ca21c1e7b6c4519aab0e8a4c14121949d3cc1d`, CRC21/21, expires 2027-01-05T21:57:03Z; XML2/2 unique Pass, MTP2/2029, 42.4758135s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| NotificationContracts.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- One notification wire declaration file generated zero mutants; two direct new record contract tests.
- Exact 7 witness paths checked against prospective #541 and carried unchanged through earlier staged overlays: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 269/315 actuales contabilizados (172 medidos, 96 cero, 1 solo inválidos, 46 restantes), 268/313 del inventario original.


### 577 — organization-job-records

- #577 organization-job-records: [run 52622144399](https://github.com/sergteje/Arquitectura/actions/runs/52622144399), SHA `0429f3bf18c13f8e822a88403ec5d9a01e300c34`, job162839089007, ZIP18186842646 854920B SHA256 `439d1f5d775c94cb4d8e7730c43f630791fdfa94074c6927a291b0bee4447ddc`, CRC21/21, expires 2027-01-05T21:57:27Z; XML2/2 unique Pass, MTP2/2029, 47.9642s, score null, no valid mutants, raw 0K/0S/0NC/0T/0CE/0I.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| OrganizationJobContracts.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- One organizational job record declaration file generated zero mutants; two direct standalone contract tests. Final proof tip changes temporary workflow only.
- Exact 7 witness paths checked against prospective #541 and carried unchanged through earlier staged overlays: only the historical test lock differs after the isolated test-only PdfPig change (0300620b3d2f78a649f6e73a865e41764639651c to 9e79e9fc80b4687e749462ff2734ed24f552aa39), plus exact accepted test overlays. Historical proof graph preserved; ordinary integrated CI required, not a retrospective rerun.
- Isolated proof: no product/dependency changes; temporary workflow excluded, branches retained.

Con este scope, total 270/315 actuales contabilizados (172 medidos, 97 cero, 1 solo inválidos, 45 restantes), 269/313 del inventario original.


## Punto de control de adopción (#310) — 30/12/2026

El árbol de backend de [#581, master 86a16803](https://github.com/sergteje/Arquitectura/commit/86a1680336ad08581bf553d1961f3c33ca6736ff) contiene **315 archivos C# productivos, de los que 270 están contabilizados (85,71% del inventario)**:

| Estado por archivo | Archivos |
|---|---:|
| Con mutantes válidos medidos | 172 |
| Revisados: cero mutantes generados | 97 |
| Sólo mutantes inválidos de compilación; sin denominador válido | 1 |
| Pendientes de evidencia de mutación | 45 |
| Inventario actual | 315 |

Los 101 registros históricos aceptados de [baselines.json](baselines.json) conservan, por muestra, su SHA, grafo de dependencias, selección, informe y categorías de mutantes. El [ledger](ledger.md) conserva la evidencia por ruta. No se agregan scores de muestras heterogéneas; un archivo sin mutantes o con sólo mutantes inválidos no tiene score. El 85,71% es progreso de inventario, no cobertura de código ni mutation score global. La issue [#310](https://github.com/sergteje/Arquitectura/issues/310) permanece abierta.

### Puertas complementarias verificadas

En ese commit exacto, las seis ejecuciones ordinarias de push quedaron en verde, con 15 checks exitosos y el único skip esperado de revisión de dependencias exclusiva de PR. La primera tentativa del workflow Auth lifecycle falló durante el arranque, antes de los tests; un único reintento autorizado verificó 35/35 casos en el mismo SHA. No se omitió el fallo inicial ni se modificaron gates.

- [Build y frontend](https://github.com/sergteje/Arquitectura/actions/runs/52639903977): 2.146 casos backend aprobados, 0 fallos, 56 omitidos por sus gates previstos; Vitest 451/451.
- [Integration](https://github.com/sergteje/Arquitectura/actions/runs/52639903972): 2.146 casos ordinarios aprobados, SQL/Redis live 15/15, AuthLive 35/35, Playwright 67/67.
- Cobertura de líneas en Integration: ordinaria **10.886/11.610 = 93,76%** (suelo 75%); combinada **10.965/11.610 = 94,44%** (suelo 82%). ReportGenerator validado contra el gate autoritativo: [artefacto 18196170363](https://github.com/sergteje/Arquitectura/actions/runs/52639903972/artifacts/18196170363), SHA256 `aa2c425d71c306ac7014d4ccec8a4c470a412634092fde0482557bcdb08a3529`.
- [Auth lifecycle](https://github.com/sergteje/Arquitectura/actions/runs/52639904077), [Dependency security](https://github.com/sergteje/Arquitectura/actions/runs/52639904059), [Deployment smoke](https://github.com/sergteje/Arquitectura/actions/runs/52639903973) y [Grid benchmark](https://github.com/sergteje/Arquitectura/actions/runs/52639904049) completados en verde.

Los tests ordinarios, de contratos, arquitectura y analizadores, integración, navegador, cobertura y benchmarks son complementarios a la mutación. Algunos ejercen rutas todavía pendientes, pero no constituyen prueba de mutación de esas rutas ni sustituyen un informe específico. Las repeticiones de suites no se suman como casos nuevos.

### Rutas pendientes: 45

Clasificación exclusiva por responsabilidad principal. Los archivos que mezclan datos declarativos y otras responsabilidades se mantienen íntegros como frontera mixta. Esta lista es un inventario de evidencia pendiente, no una lista de defectos ni un juicio de cobertura individual. No abrir shards artificiales para cumplir un porcentaje; sólo retomar un ámbito ante un caso funcional concreto, aislable y autorizado, y preservar las pruebas reales y los gates existentes.

**Composición, arranque y metadatos (11)**

- `Arquitectura.AppHost/AppHost.cs`
- `Arquitectura.Host/Program.cs`
- `Arquitectura.Host/Properties/AssemblyInfo.cs`
- `Arquitectura.Host/Web/Notifications/FailureAlertNotificationsExtensions.cs`
- `Arquitectura.ServiceDefaults/Extensions.cs`
- `Arquitectura.ServiceDefaults/ResultCounterInitialization.cs`
- `BuildingBlocks/BuildingBlocks.Infrastructure/DependencyInjection/BuildingBlocksServiceCollectionExtensions.cs`
- `Modules/Notifications/Modules.Notifications.Infrastructure/DependencyInjection/NotificationsModuleExtensions.cs`
- `Modules/Organizations/Modules.Organizations.Infrastructure/DependencyInjection/OrganizationJobPanelModuleExtensions.cs`
- `Modules/Organizations/Modules.Organizations.Infrastructure/DependencyInjection/OrganizationJobPanelOptions.cs`
- `Modules/Organizations/Modules.Organizations.Infrastructure/DependencyInjection/OrganizationsModuleExtensions.cs`

**Integración externa, adaptadores y puertos (10)**

- `Arquitectura.Host/Web/Jobs/IHangfireJobsService.cs`
- `Arquitectura.Host/Web/Jobs/IHangfireJobsStore.cs`
- `BuildingBlocks/BuildingBlocks.Infrastructure/Documents/PrivateDocumentFileStore.cs`
- `BuildingBlocks/BuildingBlocks.Infrastructure/Notifications/SmtpEmailSender.cs`
- `Modules/DataTable/Modules.DataTable.Infrastructure/Jobs/ExportRecoveryService.cs`
- `Modules/DataTable/Modules.DataTable.Infrastructure/Persistence/ExportFileStorage.cs`
- `Modules/Documents/Modules.Documents.Infrastructure/Jobs/PdfReportJob.cs`
- `Modules/LabRequests/Modules.LabRequests/Persistence/ILabRequestOutboxRepository.cs`
- `Modules/Notifications/Modules.Notifications/Contracts/INotificationWakePublisher.cs`
- `Modules/Weather/Modules.Weather.Infrastructure/Jobs/WeatherForecastJobs.cs`

**Contratos operacionales, mixtos y fronteras (24)**

- `Arquitectura.Host/Web/Jobs/JobsApiDtos.cs`
- `Arquitectura.Host/Web/Jobs/JobsEndpoints.cs`
- `Arquitectura.Host/Web/Jobs/JobsErrors.cs`
- `Modules/Auth/Modules.Auth.Api/AuthEndpoints.cs`
- `Modules/DataTable/Modules.DataTable.Api/DataTableEndpoints.cs`
- `Modules/DataTable/Modules.DataTable.Api/OrganizationDataTableEndpoints.cs`
- `Modules/Documents/Modules.Documents.Api/DocumentsEndpoints.cs`
- `Modules/LabRequests/Modules.LabRequests.Api/LabRequestsEndpoints.cs`
- `Modules/LabRequests/Modules.LabRequests/Errors/LabRequestErrors.cs`
- `Modules/LabRequests/Modules.LabRequests/Persistence/ILabRequestRepository.cs`
- `Modules/LabRequests/Modules.LabRequests/Persistence/ILabRequestTraceRepository.cs`
- `Modules/Notifications/Modules.Notifications.Api/NotificationsEndpoints.cs`
- `Modules/Notifications/Modules.Notifications.Api/OrganizationNotificationTransport.cs`
- `Modules/Notifications/Modules.Notifications/Contracts/IOrganizationNotificationSubscriptionAccess.cs`
- `Modules/Notifications/Modules.Notifications/Errors/OrganizationNotificationErrors.cs`
- `Modules/Notifications/Modules.Notifications/Persistence/IOrganizationNotificationRepository.cs`
- `Modules/Organizations/Modules.Organizations.Api/OrganizationJobEndpoints.cs`
- `Modules/Organizations/Modules.Organizations.Api/OrganizationsEndpoints.cs`
- `Modules/Organizations/Modules.Organizations/Contracts/OrganizationRbacContracts.cs`
- `Modules/Organizations/Modules.Organizations/Errors/OrganizationErrors.cs`
- `Modules/Organizations/Modules.Organizations/Persistence/IOrganizationInvitationRepository.cs`
- `Modules/Organizations/Modules.Organizations/Persistence/IOrganizationJobPanelRepository.cs`
- `Modules/Organizations/Modules.Organizations/Persistence/IOrganizationRbacRepository.cs`
- `Modules/Weather/Modules.Weather.Api/WeatherEndpoints.cs`


### 585 — organization-job-panel-composition

- #585 organization-job-panel-composition: [run 52664838233](https://github.com/sergteje/Arquitectura/actions/runs/52664838233), SHA `e379344368fef8eaf0baf3ec241ded76bab6a285`, job162981783257, ZIP18205880362 922992B SHA256 `45ccdd4a19e25913a07882e0f250e3797221098ce8ce9e3da4e9a610b1b93e26`, CRC21/21, expires 2027-01-06T02:43:42Z; XML2/2 unique Pass, MTP2/2196, 53.6909281s, 3/3 (100% de la muestra válida), raw 3K/0S/0NC/0T/0CE/1I. Dos filas de #584 movidas literalmente, sin nuevos casos ordinarios. No score global; ver README para limitaciones.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| OrganizationJobPanelModuleExtensions.cs | 3 | 0 | 0 | 0 | 0 | 1 |
| OrganizationJobPanelOptions.cs | 0 | 0 | 0 | 0 | 0 | 0 |

- IDs1–3, eliminaciones de registros en líneas13–15, detectados por los dos casos de metadatos de descriptores; ID0 (línea12) ignorado según informe, no ocultado. El record de opciones genera cero mutantes y no tiene score. No se construye proveedor ni se resuelve ningún servicio; sólo colección, registros y valores true/false.
- Las dos filas existentes de #584 se trasladan literalmente de CompositionDescriptorContractTests (blob69858bf95fa2e381cc8804e7af35c6b7dc101f97), que conserva siete casos (blob039146c54d2c727c0d8a3dc07287e7b92ac76050), a OrganizationJobPanelDescriptorContractTests (blob eecdac7b49c5b9c10241e2a5dec9f2ec462c74ee), sin variar el total de pruebas ordinarias. [Revisión residual](residual-review.md) conserva el test original como evidencia histórica de #584.
- Proof sobre master real #584 `553fe4c0eefa5f0a662c123f16086a09d8de1647`. Sin cambio de producto ni dependencias: locks tests9e79e9fc80b4687e749462ff2734ed24f552aa39, Host36877a8bfa032b4cb9a8d06b15cf4919d204ee22, AppHost5289adac3e4b21ca00215cc11623abaa7b305e6a y CPM7576bf45c4f3d1106133ca20fef1f3dccd0a34c1 idénticos. CI ordinaria integrada requerida; trigger temporal excluido, rama preservada.

Este ámbito añade dos rutas al inventario (una medida, una cero) después del checkpoint histórico #582. Contabilización tras integrar este ámbito aisladamente: 272/315 (173 medidos,98 cero,1 solo inválidos,43 pendientes), 271/313 del inventario original. No agregar puntuaciones entre ámbitos.


### 586 — weather-scheduler-contract (partial scheduler-only)

- #586 weather-scheduler-contract: [run 52664753992](https://github.com/sergteje/Arquitectura/actions/runs/52664753992), SHA `3af880b248a412c4dcb7dc25b5996100cca65311`, job162981500397, ZIP18205690938 920356B SHA256 `6cb4d4fe796257344ed7d2ddc19875b07380752f55aa22802d43ae2f4e9e7624`, CRC21/21, expires 2027-01-06T02:42:32Z; XML1/1 unique Pass, MTP1/2196, 42.3683262s, 8/28 (28.57%), raw 8K/0S/20NC/0T/0CE/4I. Whole-file evidence is partial scheduler-only; 20 NC are simulated body mutations preserved in denominator; no global score.

| Target | K | S | NC | T | CE | I |
|---|---:|---:|---:|---:|---:|---:|
| WeatherForecastJobs.cs | 8 | 0 | 20 | 0 | 0 | 4 |

- Whole-file config, one strict direct ordinary scheduler Fact already integrated by #584 at actual master `553fe4c0`. Target blob `b4830a4642446df5085a3138f0f47273c1a95715`, test blob `645cf8a9724dba51bde512649f7d49472112a698`. The mocked scheduler receives expression objects only; expressions are neither compiled nor invoked, no jobs run, no real scheduling, and no timing assertions.
- All eight detected mutants are scheduler IDs36–43 (lines77,79,83,85,89,91,95,97); 20 NC come entirely from the unexecuted simulated job bodies (lines17–47), four Ignored blocks IDs12/18/24/30 in those bodies (lines16–48). Raw valid denominator remains28; neither 100% file score nor job-body coverage is claimed.
- No production/test/dependency changes in proof; only isolated config, runner/verifier and temporary proof workflow. Temporary workflow excluded from ordinary integration. Branch retained. Compared with prior checkpoint, one previously pending path becomes measured with explicit partial behavioral limitation; the remaining simulated-body gap is retained.

### Checkpoint conjunto candidato #585–#586

Si ambos ámbitos se integran y su CI ordinaria resulta verde, el inventario pasa a **273/315** rutas registradas (174 medidas,98 cero generados,1 sólo inválidos;42 pendientes), 272/313 del inventario original. La evidencia de Weather es parcial y no acredita los cuerpos simulados. Las 45 rutas revisadas funcionalmente en #583 conservan su checkpoint histórico; #310 sigue abierto para la evidencia de mutación restante. Registro descriptivo, no puntuación global; no sumar métricas de snapshots históricos.
