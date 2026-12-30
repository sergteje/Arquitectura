# Revisión residual de 45 archivos — #583

Refs [#310](https://github.com/sergteje/Arquitectura/issues/310) y [#583](https://github.com/sergteje/Arquitectura/issues/583). Base exacta `a2db7e60d2e8cfa77ad9aebbb1299952cee93291`. Inventario y evidencias históricas en [README](README.md), [ledger](ledger.md) y [baselines](baselines.json).

**Revisados individualmente: 45/45.** La revisión no constituye una ejecución de Stryker ni mide su score. Se conservan 270/315 contabilizados por evidencia histórica (172 medidos, 97 sin mutantes, 1 sólo inválidos); 45 pendientes de evidencia específica de mutación. No se convierte una prueba ordinaria o una interfaz declarativa en un cero de mutación sin informe real.

La PR añade doce casos backend ordinarios (9 de composición, 1 del scheduler y 2 de errores funcionales), y refuerza dos casos Playwright existentes sin añadir casos de navegador. La CI de la PR debe verificar las pruebas antes de su aceptación. No hay cambios de producción, dependencias, baselines, configuración de mutación o gates. Las referencias complementarias son pruebas existentes, no una nueva ejecución individual por cada ruta.

| # | Ruta | Evidencia ordinaria o propuesta en la PR | Límite preciso |
|---:|---|---|---|
| 1 | `Arquitectura.AppHost/AppHost.cs` | Build 52644696262 (AppHost.dll) | Compilación, no ejecución independiente de Aspire. |
| 2 | `Arquitectura.Host/Program.cs` | Integration 52644696227; Deployment smoke 52644696166 | Arranque/flujo ordinario, no ejecución de mutantes del host. |
| 3 | `Arquitectura.Host/Properties/AssemblyInfo.cs` | Build 52644696262; IdentityCompositionTests | Metadatos y consumo compilado; no prueba de mutación. |
| 4 | `Arquitectura.Host/Web/Notifications/FailureAlertNotificationsExtensions.cs` | Nueva CompositionDescriptorContractTests.AlertEmailRegistration_PreservesOverridesAndSelectsDescriptorWithoutResolvingTransport | Opciones y descriptores; no transporte ni resolución de servicios. |
| 5 | `Arquitectura.ServiceDefaults/Extensions.cs` | Nueva CompositionDescriptorContractTests.DefaultHealthRegistration_RegistersLocalHealthyLivenessCheck; Deployment smoke | Comprobación local de registro, no exportadores ni host en la prueba nueva. |
| 6 | `Arquitectura.ServiceDefaults/ResultCounterInitialization.cs` | Build/Deployment smoke del checkpoint | Sin aserción específica de contador; no reflexión ni proveedor real. |
| 7 | `BuildingBlocks/BuildingBlocks.Infrastructure/DependencyInjection/BuildingBlocksServiceCollectionExtensions.cs` | Nueva CompositionDescriptorContractTests.SharedInfrastructure_RegistersOptionsAndFallbackDescriptorsWithoutResolvingThem | Configuración sintética y descriptores sin conexiones. |
| 8 | `Modules/Notifications/Modules.Notifications.Infrastructure/DependencyInjection/NotificationsModuleExtensions.cs` | Nueva CompositionDescriptorContractTests.NotificationsRegistration_DeclaresRequiredConsumerAndOrdinaryScopedServices | Metadatos de registro; no entrega ni políticas de suscripción. |
| 9 | `Modules/Organizations/Modules.Organizations.Infrastructure/DependencyInjection/OrganizationJobPanelModuleExtensions.cs` | Nueva CompositionDescriptorContractTests.OrganizationJobPanelRegistration_PreservesExplicitReportOption | Opciones y descriptores, sin invocar servicios. |
| 10 | `Modules/Organizations/Modules.Organizations.Infrastructure/DependencyInjection/OrganizationJobPanelOptions.cs` | Nueva CompositionDescriptorContractTests.OrganizationJobPanelRegistration_PreservesExplicitReportOption | Instancia de opciones true/false; no mutación. |
| 11 | `Modules/Organizations/Modules.Organizations.Infrastructure/DependencyInjection/OrganizationsModuleExtensions.cs` | Nueva CompositionDescriptorContractTests.OrganizationsRegistration_DeclaresSettingsAndDocumentSeriesScopedServices | Registro de servicios ordinarios; no políticas ni repositorios reales. |
| 12 | `Arquitectura.Host/Web/Jobs/IHangfireJobsService.cs` | JobsApiTests; HangfireJobsServiceTests | Puerto declarativo; sin servicio externo ni mutación del archivo. |
| 13 | `Arquitectura.Host/Web/Jobs/IHangfireJobsStore.cs` | JobsApiTests; HangfireJobsStoreTests | Puerto declarativo; pruebas con fixture local, no almacén real. |
| 14 | `BuildingBlocks/BuildingBlocks.Infrastructure/Documents/PrivateDocumentFileStore.cs` | PrivateDocumentFileStoreTests (publicación, lectura y eliminación) | Evidencia ordinaria en almacenamiento temporal; no mutaciones de límites de almacenamiento. |
| 15 | `BuildingBlocks/BuildingBlocks.Infrastructure/Notifications/SmtpEmailSender.cs` | SmtpEmailSenderTests (configuración faltante) | Entrega real requiere SMTP; sin envío/red ni prueba nueva. |
| 16 | `Modules/DataTable/Modules.DataTable.Infrastructure/Jobs/ExportRecoveryService.cs` | DataTableExportTests; RecoveryClockTests | Recuperación/cancelación ordinarias ya verificadas; éxito usa almacenamiento temporal. |
| 17 | `Modules/DataTable/Modules.DataTable.Infrastructure/Persistence/ExportFileStorage.cs` | DataTableExportTests (escritura y lectura de stream) | Almacenamiento temporal real en tests existentes; sin mutación específica. |
| 18 | `Modules/Documents/Modules.Documents.Infrastructure/Jobs/PdfReportJob.cs` | PdfReportJobTests (publicación real y orquestación ordinaria) | Éxito utiliza renderizador y archivo temporal; sin nueva prueba redundante. |
| 19 | `Modules/LabRequests/Modules.LabRequests/Persistence/ILabRequestOutboxRepository.cs` | LabRequestOutboxWorkerTests | Puerto declarativo consumido por tests existentes; no afirmar persistencia real de la interfaz. |
| 20 | `Modules/Notifications/Modules.Notifications/Contracts/INotificationWakePublisher.cs` | OrganizationInboxTests | Puerto declarativo; sin prueba de entrega, routing ni políticas. |
| 21 | `Modules/Weather/Modules.Weather.Infrastructure/Jobs/WeatherForecastJobs.cs` | Nueva WeatherScheduleContractTests.RegistersAllFourRecurringSchedulesWithExactTargets; JobsAbstractionTests | Cuatro registros, cron y método esperado; no ejecutar las tareas. |
| 22 | `Arquitectura.Host/Web/Jobs/JobsApiDtos.cs` | JobsApiTests; JobsStateBoundaryTests | DTO/mapeo existente, frontera mixta; no mutación completa. |
| 23 | `Arquitectura.Host/Web/Jobs/JobsEndpoints.cs` | JobsApiTests; JobsStateBoundaryTests | API ordinaria existente; límites de endpoint fuera del scope. |
| 24 | `Arquitectura.Host/Web/Jobs/JobsErrors.cs` | Nueva OperationalErrorFactoryContractTests.JobAvailabilityAndStateConflictFactoriesPreserveTheirErrorContracts; JobsApiTests | Código, categoría y mensaje de errores operacionales únicamente. |
| 25 | `Modules/Auth/Modules.Auth.Api/AuthEndpoints.cs` | AccountRecoveryEndpointTests; OwnSessionEndpointTests; AuthLifecycleLiveTests | Evidencia existente; sin nuevas pruebas de política o seguridad. |
| 26 | `Modules/DataTable/Modules.DataTable.Api/DataTableEndpoints.cs` | DataTableDataEndpointProbeTests; DataTableExportEndpointProbeTests; DataTableViewsTests | Contratos API existentes; frontera mixta, no mutación nueva. |
| 27 | `Modules/DataTable/Modules.DataTable.Api/OrganizationDataTableEndpoints.cs` | LabRequestScopedGridEndpointTests; LabRequestScopedGridTests; LabRequestScopedGridLiveTests | Contratos ordinarios existentes; sin cambios de frontera. |
| 28 | `Modules/Documents/Modules.Documents.Api/DocumentsEndpoints.cs` | DocumentsEndpointTests; DocumentServiceTests; DocumentStorageLiveTests | Evidencia existente; sin nueva prueba de política. |
| 29 | `Modules/LabRequests/Modules.LabRequests.Api/LabRequestsEndpoints.cs` | LabRequestEndpointTests; LabRequestSubmissionEndpointTests; LabRequestWorkflowEndpointTests | Contratos ordinarios existentes; no mutación de endpoint. |
| 30 | `Modules/LabRequests/Modules.LabRequests/Errors/LabRequestErrors.cs` | Nueva OperationalErrorFactoryContractTests.LabRequestBusinessFactoriesPreserveTheirErrorContracts; LabRequestRepositoryContractTests | Tres errores funcionales ordinarios, sin políticas. |
| 31 | `Modules/LabRequests/Modules.LabRequests/Persistence/ILabRequestRepository.cs` | LabRequestRepositoryContractTests; LabRequestHistoryRepositoryTests | Interfaz declarativa: pruebas de implementación, no mutación del puerto. |
| 32 | `Modules/LabRequests/Modules.LabRequests/Persistence/ILabRequestTraceRepository.cs` | LabRequestTraceRepositoryTests; LabRequestTraceContextLiveTests | Interfaz declarativa: evidencia del consumidor/implementación. |
| 33 | `Modules/Notifications/Modules.Notifications.Api/NotificationsEndpoints.cs` | OrganizationNotificationEndpointTests; OrganizationNotificationLiveTests | API/notificaciones existentes; frontera mixta sin mutación. |
| 34 | `Modules/Notifications/Modules.Notifications.Api/OrganizationNotificationTransport.cs` | OrganizationNotificationTransportTests | Transporte mixto; sin pruebas nuevas de política/transporte. |
| 35 | `Modules/Notifications/Modules.Notifications/Contracts/IOrganizationNotificationSubscriptionAccess.cs` | OrganizationNotificationTransportTests; OrganizationInboxTests | Declaración de política; no prueba nueva ni mutación. |
| 36 | `Modules/Notifications/Modules.Notifications/Errors/OrganizationNotificationErrors.cs` | OrganizationInboxTests; OrganizationNotificationTransportTests | Errores mixtos generados; no asignar cero sin informe. |
| 37 | `Modules/Notifications/Modules.Notifications/Persistence/IOrganizationNotificationRepository.cs` | OrganizationInboxTests; OrganizationNotificationEndpointTests | Puerto declarativo; evidencia del consumidor, no mutación. |
| 38 | `Modules/Organizations/Modules.Organizations.Api/OrganizationJobEndpoints.cs` | OrganizationJobEndpointsTests; OrganizationJobPanelTests | Ruta/servicio existentes; frontera mixta no mutada. |
| 39 | `Modules/Organizations/Modules.Organizations.Api/OrganizationsEndpoints.cs` | OrganizationEndpointTests; OrganizationInvitationEndpointTests | Endpoints existentes, sin prueba nueva de política. |
| 40 | `Modules/Organizations/Modules.Organizations/Contracts/OrganizationRbacContracts.cs` | OrganizationRbacTests | Declaraciones de roles/permisos; sin nueva prueba de política. |
| 41 | `Modules/Organizations/Modules.Organizations/Errors/OrganizationErrors.cs` | OrganizationRbacTests; OrganizationInvitationTests | Errores mixtos; no asumir cero mutantes. |
| 42 | `Modules/Organizations/Modules.Organizations/Persistence/IOrganizationInvitationRepository.cs` | OrganizationInvitationTests; OrganizationInvitationEndpointTests | Puerto declarativo, sin prueba nueva de política ni entrega externa. |
| 43 | `Modules/Organizations/Modules.Organizations/Persistence/IOrganizationJobPanelRepository.cs` | OrganizationJobPanelTests; OrganizationJobPanelRepositoryTests (#538) | Interfaz de panel; evidencia de contrato existente, no mutación. |
| 44 | `Modules/Organizations/Modules.Organizations/Persistence/IOrganizationRbacRepository.cs` | OrganizationRbacTests | Puerto de persistencia declarativo; no prueba nueva de política. |
| 45 | `Modules/Weather/Modules.Weather.Api/WeatherEndpoints.cs` | weather.spec.ts; WeatherForecastHandlerTests | Dos acciones UI ordinarias reforzadas: alta 201/DTO/Location y baja 204 vacía. Listado directo no ejercitado por frontend; no añadir fixture especulativo. |

La decisión de no abrir un shard artificial es distinta de excluir definitivamente un archivo. Reconsiderar mutation testing sólo cuando exista un caso funcional concreto, aislado y representativo que pueda ejecutarse y producir un informe fiable. Mantener el #310 abierto para los límites no medidos. Los flujos de seguridad, integración externa y producción quedan fuera de esta revisión.


## Evidencia posterior: #585, composición de panel de trabajos

Los registros originales de #584 de OrganizationJobPanelModuleExtensions.cs y OrganizationJobPanelOptions.cs conservan su referencia histórica a CompositionDescriptorContractTests. En el proof aislado #585 se trasladaron literalmente las dos filas del método OrganizationJobPanelRegistration_PreservesExplicitReportOption a OrganizationJobPanelDescriptorContractTests; la clase original conserva sus otros siete casos. Sin incremento del total ordinario, sin resolución de servicios y sin pruebas de política.

[Run exacto 52664838233](https://github.com/sergteje/Arquitectura/actions/runs/52664838233): XML2/2, MTP2/2196, registro 3/3 mutantes válidos (1 ignorado), record de opciones cero generados y sin score. Ver [README](README.md) y [ledger](ledger.md) para identidad y evidencia. Este nuevo informe acredita únicamente estas dos rutas y no cambia la revisión ordinaria histórica de las demás.


## Evidencia posterior #586 — Weather scheduler

La fila21 revisada por #583 dispone ahora de evidencia de mutación parcial: run52664753992, SHA `3af880b248a412c4dcb7dc25b5996100cca65311`, 1/1 Pass y selección estricta1/2196. Ocho mutantes del programador detectados; veinte mutantes sin cubrir pertenecen a los cuerpos simulados, cuatro ignorados; score bruto8/28=28,57%, no cobertura total del archivo. Véase [README](README.md) y ledger para evidencia y límites. No se ejecutan las expresiones ni tareas, no scheduling real. La revisión residual original permanece intacta como checkpoint histórico.
