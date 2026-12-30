#:property PublishAot=false
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

if (args.Length != 3) throw new ArgumentException("Expected report directory, allowlisted shard and trusted archive root");
var output = Path.GetFullPath(args[0]);
var scope = args[1];
var (projectDirectory, relativeFiles, testClasses) = scope switch
{
    "numerics" => ("BuildingBlocks/BuildingBlocks.Abstractions",
        new[] { "Numerics/Currency.cs", "Numerics/Money.cs", "Numerics/Quantity.cs", "Numerics/ScaledInteger.cs" },
        new[] { "Arquitectura.Tests.Numerics.ScaledNumberTests" }),
    "http-results" => ("BuildingBlocks/BuildingBlocks.AspNetCore",
        new[] { "ResultStatus.cs", "ResultHttpResults.cs", "RequestResultHttpResults.cs" },
        new[] { "Arquitectura.Tests.Host.ResultHttpResultsTests", "Arquitectura.Tests.Host.RequestResultHttpResultsTests" }),
    "organizations-access" => ("Modules/Organizations/Modules.Organizations",
        new[] { "Features/OrganizationAccess.cs", "Features/OrganizationRbac.cs", "Features/OrganizationRbacHandlers.cs", "Features/WorkContext.cs" },
        new[] { "Arquitectura.Tests.Modules.OrganizationAccessTests", "Arquitectura.Tests.Modules.OrganizationRbacTests", "Arquitectura.Tests.Modules.WorkContextTests" }),
    "auth-credentials" => ("Modules/Auth/Modules.Auth",
        new[] { "Features/Auth/PasswordHasher.cs", "Services/RefreshTokenHash.cs", "Services/AccountRecovery.cs" },
        new[] { "Arquitectura.Tests.Modules.PasswordHasherTests", "Arquitectura.Tests.Modules.LoginCommandHandlerTests",
            "Arquitectura.Tests.Modules.ChangePasswordCommandHandlerTests", "Arquitectura.Tests.Modules.AccountRecoveryHandlerTests" }),
    "auth-sessions" => ("Modules/Auth/Modules.Auth",
        new[] { "Features/Auth/Handlers/AuthHandlers.cs", "Features/Auth/Handlers/OwnSessionHandlers.cs" },
        new[] { "Arquitectura.Tests.Modules.LoginCommandHandlerTests", "Arquitectura.Tests.Modules.ChangePasswordCommandHandlerTests",
            "Arquitectura.Tests.Modules.OwnSessionHandlerTests", "Arquitectura.Tests.Host.PasswordChangeBoundaryTests", "Arquitectura.Tests.Host.OwnSessionEndpointTests",
            "Arquitectura.Tests.Modules.RegisterLogoutCommandHandlerTests", "Arquitectura.Tests.Modules.AuthClockTests" }),
    "auth-recovery-validation" => ("Modules/Auth/Modules.Auth",
        new[] { "Features/Auth/Handlers/AccountRecoveryHandlers.cs", "Features/Auth/Validators/AuthValidators.cs",
            "Features/Auth/Validators/AccountRecoveryValidators.cs", "Features/Auth/Validators/OwnSessionValidators.cs" },
        new[] { "Arquitectura.Tests.Modules.AccountRecoveryHandlerTests", "Arquitectura.Tests.Mediator.ContractValidationGoldenTests",
            "Arquitectura.Tests.Host.AccountRecoveryEndpointTests", "Arquitectura.Tests.Host.PasswordChangeBoundaryTests",
            "Arquitectura.Tests.Host.OwnSessionEndpointTests", "Arquitectura.Tests.Host.IdentityCompositionTests",
            "Arquitectura.Tests.Modules.AuthContractValidatorTests" }),
    "lab-pricing-custom-fields" => ("Modules/LabRequests/Modules.LabRequests",
        new[] { "Features/LabRequestPricingRules.cs", "Features/LabCustomFieldRules.cs" },
        new[] { "Arquitectura.Tests.Numerics.LabRequestPricingTests", "Arquitectura.Tests.Modules.LabCustomFieldRulesTests",
            "Arquitectura.Tests.Persistence.LabRequestRepositoryContractTests", "Arquitectura.Tests.Persistence.LabCustomFieldRepositoryTests" }),
    "auth-domain-contracts" => ("Modules/Auth/Modules.Auth",
        new[] { "Contracts/AccountRecoveryContracts.cs", "Contracts/SessionManagementContracts.cs", "Domain/User.cs", "Errors/AuthErrors.cs" },
        new[] { "Arquitectura.Tests.Modules.LoginCommandHandlerTests", "Arquitectura.Tests.Modules.RegisterLogoutCommandHandlerTests",
            "Arquitectura.Tests.Modules.ChangePasswordCommandHandlerTests", "Arquitectura.Tests.Modules.OwnSessionHandlerTests", "Arquitectura.Tests.Modules.AccountRecoveryHandlerTests",
            "Arquitectura.Tests.Host.AccountRecoveryEndpointTests", "Arquitectura.Tests.Host.OwnSessionEndpointTests", "Arquitectura.Tests.Host.PasswordChangeBoundaryTests" }),
    "lab-request-workflow" => ("Modules/LabRequests/Modules.LabRequests",
        new[] { "Features/LabRequestSubmission.cs", "Features/LabRequestTransition.cs" },
        new[] { "Arquitectura.Tests.Modules.LabRequestSubmissionTests", "Arquitectura.Tests.Modules.LabRequestTransitionTests", "Arquitectura.Tests.Modules.LabRequestWorkflowActivityTests" }),
    "auth-declarations" => ("Modules/Auth/Modules.Auth",
        new[] { "Contracts/AuthCommands.cs", "Contracts/AuthDtos.cs", "Persistence/IUserRepository.cs", "Services/IJwtTokenService.cs", "Properties/AssemblyInfo.cs" },
        new[] { "Arquitectura.Tests.Modules.LoginCommandHandlerTests", "Arquitectura.Tests.Modules.RegisterLogoutCommandHandlerTests", "Arquitectura.Tests.Modules.OwnSessionHandlerTests",
            "Arquitectura.Tests.Host.OwnSessionEndpointTests", "Arquitectura.Tests.Host.PasswordChangeBoundaryTests",
            "Arquitectura.Tests.Modules.AuthClockTests" }),
    "lab-request-service-validation" => ("Modules/LabRequests/Modules.LabRequests",
        new[] { "Features/LabRequestValidators.cs", "Features/LabRequestService.cs", "Features/LabRequestHandlers.cs", "Features/LabRequestAuditHandlers.cs" },
        new[] { "Arquitectura.Tests.Modules.LabRequestTests", "Arquitectura.Tests.Modules.LabRequestHistoryTests",
            "Arquitectura.Tests.Modules.LabCustomFieldServiceTests", "Arquitectura.Tests.Modules.DocumentSeriesTests" }),
    "lab-request-import-core" => ("Modules/LabRequests/Modules.LabRequests",
        new[] { "Importing/LabRequestImportService.cs", "Importing/LabRequestImportHandlers.cs",
            "Importing/LabRequestImportContracts.cs", "Importing/LabRequestImportErrors.cs", "Contracts/LabRequestImportContracts.cs" },
        new[] { "Arquitectura.Tests.Modules.LabRequestImportTests" }),
    "lab-request-trace" => ("Modules/LabRequests/Modules.LabRequests",
        new[] { "Features/LabRequestTrace.cs" },
        new[] { "Arquitectura.Tests.Modules.LabRequestTraceTests" }),
    "weather-core" => ("Modules/Weather/Modules.Weather",
        new[] { "Features/Weather/Validators/WeatherForecastValidators.cs", "Features/Weather/WeatherVersion.cs",
            "Features/Weather/Handlers/WeatherForecastHandlers.cs", "Features/Weather/Mapping/WeatherForecastMapper.cs" },
        new[] { "Arquitectura.Tests.Modules.WeatherCommandValidatorTests", "Arquitectura.Tests.Modules.WeatherForecastHandlerTests",
            "Arquitectura.Tests.Modules.WeatherForecastMapperTests", "Arquitectura.Tests.Mediator.ContractValidationGoldenTests" }),
    "organizations-invitations" => ("Modules/Organizations/Modules.Organizations",
        new[] { "Features/OrganizationInvitations.cs", "Features/OrganizationInvitationHandlers.cs", "Contracts/OrganizationInvitationContracts.cs" },
        new[] { "Arquitectura.Tests.Modules.OrganizationInvitationTests" }),
    "organizations-settings-series" => ("Modules/Organizations/Modules.Organizations",
        new[] { "Features/OrganizationSettingsService.cs", "Features/OrganizationSettingsHandlers.cs", "Features/DocumentSeriesService.cs" },
        new[] { "Arquitectura.Tests.Modules.OrganizationSettingsTests", "Arquitectura.Tests.Modules.DocumentSeriesTests" }),
    "organizations-job-panel" => ("Modules/Organizations/Modules.Organizations",
        new[] { "Features/OrganizationJobPanel.cs", "Errors/OrganizationJobErrors.cs" },
        new[] { "Arquitectura.Tests.OrganizationJobs.OrganizationJobPanelTests" }),
    "datatable-query-rules" => ("Modules/DataTable/Modules.DataTable",
        new[] { "Features/DataTable/Validators/DataTableQueryRules.cs", "Features/DataTable/Validators/DataTableGroupByRules.cs", "Contracts/GroupByJsonConverter.cs" },
        new[] { "Arquitectura.Tests.Modules.DataTableGridDataTests", "Arquitectura.Tests.Modules.DataTableDataProbeTests", "Arquitectura.Tests.Modules.LabRequestScopedGridTests" }),
    "datatable-definitions-execution" => ("Modules/DataTable/Modules.DataTable",
        new[] { "Contracts/DataTableOperators.cs", "Providers/GridAggregatePlan.cs", "Providers/GridDataProviderRegistry.cs", "Features/DataTable/Handlers/DataTableDefinitionHandlers.cs", "Features/DataTable/Handlers/DataTableGridDataHandlers.cs" },
        new[] { "Arquitectura.Tests.Modules.DataTableDefinitionTests", "Arquitectura.Tests.Modules.GridAggregatePlanTests", "Arquitectura.Tests.Modules.DataTableExposureTests", "Arquitectura.Tests.Modules.DataTableBaselineProbesTests", "Arquitectura.Tests.Modules.DataTableGridDataTests", "Arquitectura.Tests.Modules.LabRequestScopedGridTests" }),
    "datatable-preferences-views" => ("Modules/DataTable/Modules.DataTable",
        new[] { "Features/DataTable/Validators/DataTablePreferencesRules.cs", "Features/DataTable/Validators/DataTableViewRules.cs", "Features/DataTable/Handlers/DataTablePreferencesHandlers.cs", "Features/DataTable/Handlers/DataTableViewsHandlers.cs" },
        new[] { "Arquitectura.Tests.Modules.DataTablePreferencesTests", "Arquitectura.Tests.Modules.DataTableViewsTests", "Arquitectura.Tests.Modules.LabRequestScopedGridTests" }),
    "datatable-export-contract" => ("Modules/DataTable/Modules.DataTable",
        new[] { "Contracts/DataTableDtos.cs", "Features/DataTable/Validators/DataTableExportShapeRules.cs", "Persistence/ExportFilterPayload.cs", "Features/DataTable/Handlers/DataTableHandlers.cs", "Features/DataTable/Handlers/DataTableExportStatusHandlers.cs" },
        new[] { "Arquitectura.Tests.Modules.DataTableExportContractTests", "Arquitectura.Tests.Modules.LabRequestScopedExportContractTests", "Arquitectura.Tests.Modules.DataTableExportPayloadTests", "Arquitectura.Tests.Modules.GridAccessPolicyTests", "Arquitectura.Tests.Modules.DataTableExposureTests", "Arquitectura.Tests.Mediator.ContractValidationGoldenTests", "Arquitectura.Tests.Modules.LabRequestScopedExportMalformedProjectionTests", "Arquitectura.Tests.Modules.ExportExpiryClockTests" }),
    "datatable-validators" => ("Modules/DataTable/Modules.DataTable",
        new[] { "Features/DataTable/Validators/DataTableValidators.cs" },
        new[] { "Arquitectura.Tests.Modules.DataTableDefinitionTests", "Arquitectura.Tests.Modules.DataTableDataProbeTests", "Arquitectura.Tests.Modules.DataTablePreferencesTests", "Arquitectura.Tests.Modules.DataTableViewsTests", "Arquitectura.Tests.Modules.DataTableExportContractTests", "Arquitectura.Tests.Mediator.ContractValidationGoldenTests", "Arquitectura.Tests.Modules.DataTableValidatorBoundaryTests" }),
    "datatable-scoped-query-service" => ("Modules/DataTable/Modules.DataTable",
        new[] { "Scoped/LabRequestGridQueryRules.cs", "Scoped/LabRequestGridService.cs" },
        new[] { "Arquitectura.Tests.Modules.LabRequestScopedGridTests", "Arquitectura.Tests.Modules.LabRequestScopedExportContractTests" }),
    "query-caching" => ("BuildingBlocks/BuildingBlocks.Abstractions",
        new[] { "Caching/QueryCachingExtensions.cs" },
        new[] { "Arquitectura.Tests.Caching.QueryCachingExtensionsTests", "Arquitectura.Tests.Modules.WeatherForecastHandlerTests" }),
    "documents-service" => ("Modules/Documents/Modules.Documents",
        new[] { "Features/DocumentService.cs" },
        new[] { "Arquitectura.Tests.Documents.DocumentServiceTests" }),
    "pdf-report-jobs" => ("Modules/Documents/Modules.Documents",
        new[] { "Features/PdfReportJobService.cs", "Errors/PdfReportJobErrors.cs" },
        new[] { "Arquitectura.Tests.Documents.PdfReportJobServiceTests" }),
    "sql-error-classification" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "Persistence/SqlErrorClassification.cs" },
        new[] { "Arquitectura.Tests.Persistence.SqlErrorClassificationTests" }),
    "abstractions-domain" => ("BuildingBlocks/BuildingBlocks.Abstractions",
        new[] { "Domain/Entity.cs", "Specifications/Specification.cs", "Pagination/Pagination.cs" },
        new[] { "Arquitectura.Tests.Domain.EntityTests", "Arquitectura.Tests.Domain.AuditableEntityTests",
            "Arquitectura.Tests.Domain.SpecificationTests", "Arquitectura.Tests.Domain.PaginatedResultTests" }),
    "organization-inbox" => ("Modules/Notifications/Modules.Notifications",
        new[] { "Features/OrganizationInbox.cs", "Features/OrganizationNotificationSubscriptionAccess.cs", "Features/OrganizationInboxHandlers.cs", "Contracts/NotificationScopeId.cs" },
        new[] { "Arquitectura.Tests.Modules.OrganizationInboxTests" }),
    "cache-invalidation" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "Behaviors/CacheInvalidationBehavior.cs" },
        new[] { "Arquitectura.Tests.Caching.CacheInvalidationBehaviorTests" }),
    "mediator-resilience" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "Behaviors/MediatorResiliencePolicy.cs", "Behaviors/ResilienceBehavior.cs", "DependencyInjection/MediatorResilienceServiceCollectionExtensions.cs" },
        new[] { "Arquitectura.Tests.Mediator.ResilienceBehaviorTests" }),
    "host-security-boundaries" => ("Arquitectura.Host",
        new[] { "Identity/CurrentUser.cs", "Configuration/ProductionDeploymentSettings.cs", "Web/Middleware/ApiKeyMiddleware.cs",
            "Web/Middleware/LogBodyRedactor.cs", "Web/Middleware/RequestResponseLoggingMiddleware.cs", "Web/Jobs/JobsApiAuthorizationFilter.cs" },
        new[] { "Arquitectura.Tests.Host.ApiKeyMiddlewareEdgeCaseTests", "Arquitectura.Tests.Host.ApiKeyMiddlewareTests",
            "Arquitectura.Tests.Host.CurrentUserTests", "Arquitectura.Tests.Host.ProductionDeploymentSettingsTests",
            "Arquitectura.Tests.Host.JobsApiAuthorizationFilterTests", "Arquitectura.Tests.Host.LogBodyRedactorTests",
            "Arquitectura.Tests.Host.RequestResponseLoggingMiddlewareTests" }),
    "auth-infrastructure-issuance" => ("Modules/Auth/Modules.Auth.Infrastructure",
        new[] { "Auth/JwtTokenService.cs", "Auth/JwtOptions.cs", "Auth/AccountRecoveryOptions.cs", "DependencyInjection/AuthModuleExtensions.cs" },
        new[] { "Arquitectura.Tests.Modules.AuthClockTests", "Arquitectura.Tests.Modules.AccountRecoveryOptionsTests" }),
    "datatable-access-policy" => ("Modules/DataTable/Modules.DataTable",
        new[] { "Providers/GridAccessPolicy.cs", "Scoped/LabRequestGridAccess.cs", "Scoped/LabRequestGridErrors.cs", "Scoped/ILabRequestGridRepository.cs", "Contracts/DataTableRequests.cs" },
        new[] { "Arquitectura.Tests.Modules.GridAccessPolicyTests", "Arquitectura.Tests.Modules.LabRequestScopedGridTests" }),
    "jobs-adapters-registration" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "Jobs/BackgroundJobFilterProvider.cs", "Jobs/HangfireBackgroundJobQueue.cs", "Jobs/HangfireRecurringJobScheduler.cs", "Jobs/JobServiceCollectionExtensions.cs", "Jobs/UnavailableBackgroundJobQueue.cs", "Jobs/UnavailableRecurringJobScheduler.cs" },
        new[] { "Arquitectura.Tests.Jobs.JobsAbstractionTests" }),
    "notification-transport-security" => ("Modules/Notifications/Modules.Notifications.Api",
        new[] { "OrganizationNotificationsHub.cs", "HubNotificationWakePublisher.cs" },
        new[] { "Arquitectura.Tests.Host.OrganizationNotificationTransportTests" }),
    "email-notification-rendering" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "Notifications/EmailTemplateRenderer.cs", "Notifications/EmailNotificationOptions.cs",
            "Notifications/FailureAlertDeduplicator.cs", "Notifications/FailureAlertEmail.cs", "Notifications/JobLifecycleEmail.cs" },
        new[] { "Arquitectura.Tests.Notifications.FailureAlertDeduplicatorTests", "Arquitectura.Tests.Notifications.EmailTemplateRendererTests",
            "Arquitectura.Tests.Notifications.EmailNotificationOptionsTests", "Arquitectura.Tests.Notifications.JobLifecycleEmailTests",
            "Arquitectura.Tests.Notifications.RedisFailureAlertDeduplicatorTests" }),
    "lab-custom-field-boundaries" => ("Modules/LabRequests/Modules.LabRequests",
        new[] { "Features/LabCustomFieldHandlers.cs", "Features/LabCustomFieldValidators.cs", "Contracts/LabCustomFieldContracts.cs" },
        new[] { "Arquitectura.Tests.Modules.LabCustomFieldRulesTests", "Arquitectura.Tests.Modules.LabCustomFieldServiceTests" }),
    "organization-repository-contracts" => ("Modules/Organizations/Modules.Organizations.Infrastructure",
        new[] { "Persistence/OrganizationRbacRepository.cs", "Persistence/OrganizationRepository.cs",
            "Persistence/DocumentSeriesRepository.cs", "Persistence/OrganizationSettingsRepository.cs", "Persistence/WorkContextRepository.cs" },
        new[] { "Arquitectura.Tests.Persistence.OrganizationRbacRepositoryContractTests", "Arquitectura.Tests.Persistence.OrganizationRbacRepositoryFailureTests",
            "Arquitectura.Tests.Persistence.OrganizationRepositoryFailureTests", "Arquitectura.Tests.Persistence.RepositoryResponseResultTests" }),
    "infra-cache-persistence" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "Caching/RedisCacheService.cs", "Persistence/UnitOfWork.cs", "Persistence/DbConnectionFactory.cs" },
        new[] { "Arquitectura.Tests.Caching.RedisCacheServiceTests", "Arquitectura.Tests.Caching.RedisCacheFailureBoundaryTests",
            "Arquitectura.Tests.Persistence.UnitOfWorkBoundaryTests", "Arquitectura.Tests.Persistence.DbConnectionFactoryTests" }),
    "infra-health-checks" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "HealthChecks/InfrastructureHealthChecks.cs" },
        new[] { "Arquitectura.Tests.Persistence.InfrastructureHealthCheckTests", "Arquitectura.Tests.Persistence.SqlHealthCheckBoundaryTests", "Arquitectura.Tests.Persistence.SqlHealthCheckCancellationProbe" }),
    "datatable-sql-provider-contracts" => ("Modules/DataTable/Modules.DataTable.Infrastructure",
        new[] { "Persistence/Providers/GridQueryPayload.cs", "Persistence/Providers/WeatherForecastGridDataProvider.cs", "Persistence/Scoped/LabRequestGridDataProvider.cs", "Persistence/Scoped/LabRequestGridRepository.cs" },
        new[] { "Arquitectura.Tests.Modules.DataTableGridDataTests", "Arquitectura.Tests.Persistence.LabRequestGridRepositoryTests" }),
    "import-stream-guard" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "Importing/ImportFileReader.cs", "Importing/ImportInputStream.cs", "Importing/ImportReadLimits.cs", "Importing/XlsxPackageGuard.cs" },
        new[] { "Arquitectura.Tests.Importing.ImportFileReaderTests", "Arquitectura.Tests.Importing.ImportPackageBoundaryTests" }),
    "documents-durability" => ("Modules/Documents/Modules.Documents.Infrastructure",
        new[] { "Jobs/DocumentRecoveryService.cs", "Jobs/PdfReportDispatchService.cs", "Persistence/DocumentRepository.cs", "Persistence/PdfReportJobRepository.cs" },
        new[] { "Arquitectura.Tests.Documents.DocumentRecoveryTests", "Arquitectura.Tests.Documents.PdfReportDispatchTests", "Arquitectura.Tests.Documents.DocumentRepositoryFailureTests", "Arquitectura.Tests.Documents.PdfReportJobRepositoryContractTests", "Arquitectura.Tests.Documents.PdfReportJobRepositoryFailureTests" }),
    "lab-request-workflow-persistence" => ("Modules/LabRequests/Modules.LabRequests.Infrastructure",
        new[] { "Persistence/LabRequestSubmissionRepository.cs", "Persistence/LabRequestTransitionRepository.cs", "Persistence/LabRequestCorrelation.cs", "Persistence/LabRequestOutboxRepository.cs" },
        new[] { "Arquitectura.Tests.Persistence.LabRequestSubmissionRepositoryTests", "Arquitectura.Tests.Persistence.LabRequestSubmissionTransactionContractTests", "Arquitectura.Tests.Persistence.LabRequestTransitionRepositoryTests", "Arquitectura.Tests.Persistence.LabRequestOutboxRepositoryTests" }),
    "host-jobs-state-boundaries" => ("Arquitectura.Host",
        new[] { "Web/Jobs/HangfireJobsService.cs", "Web/Jobs/HangfireJobsStore.cs", "Web/Jobs/JobQueryRules.cs" },
        new[] { "Arquitectura.Tests.Host.HangfireJobsStoreTests", "Arquitectura.Tests.Host.HangfireJobsServiceTests", "Arquitectura.Tests.Host.JobsStateBoundaryTests" }),
    "labrequest-projection-contracts" => ("Modules/LabRequests/Modules.LabRequests.Infrastructure",
        new[] { "Persistence/LabRequestRepository.cs", "Persistence/LabRequestTraceRepository.cs", "Persistence/LabRequestReportReader.cs" },
        new[] { "Arquitectura.Tests.Persistence.LabRequestRepositoryContractTests", "Arquitectura.Tests.Persistence.LabRequestRepositoryFailureTests", "Arquitectura.Tests.Persistence.LabRequestHistoryRepositoryTests", "Arquitectura.Tests.Persistence.LabRequestAuditRepositoryTests", "Arquitectura.Tests.Persistence.LabCustomFieldRepositoryTests", "Arquitectura.Tests.Persistence.LabRequestTraceRepositoryTests", "Arquitectura.Tests.Documents.PdfReportSourceReaderTests" }),
    "datatable-export-composition-repository" => ("Modules/DataTable/Modules.DataTable.Infrastructure",
        new[] { "Persistence/DataTableRepository.cs", "Jobs/BackgroundJobExportJobQueue.cs", "Jobs/DataTableExportOptions.cs", "DependencyInjection/DataTableModuleExtensions.cs" },
        new[] { "Arquitectura.Tests.Modules.DataTableBaselineProbesTests", "Arquitectura.Tests.Persistence.LabRequestGridRepositoryTests", "Arquitectura.Tests.Modules.DataTableExportInfrastructureContractTests" }),
    "labrequest-import-reader" => ("Modules/LabRequests/Modules.LabRequests.Infrastructure",
        new[] { "Importing/LabRequestImportReader.cs" },
        new[] { "Arquitectura.Tests.Modules.LabRequestImportTests" }),
    "labrequest-import-repository" => ("Modules/LabRequests/Modules.LabRequests.Infrastructure",
        new[] { "Importing/LabRequestImportRepository.cs" },
        new[] { "Arquitectura.Tests.Persistence.LabRequestImportRepositoryTests" }),
    "host-http-defense-boundaries" => ("Arquitectura.Host",
        new[] { "Web/Middleware/GlobalExceptionHandler.cs", "Web/Middleware/SecurityHeadersMiddleware.cs", "Web/Middleware/HangfireDashboardAuthorizationFilter.cs" },
        new[] { "Arquitectura.Tests.Host.GlobalExceptionHandlerTests", "Arquitectura.Tests.Host.HostHttpDefenseTests" }),
    "infra-observability-safety" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "Jobs/DurableJobTrace.cs", "Behaviors/LoggingBehavior.cs" },
        new[] { "Arquitectura.Tests.Modules.DurableJobTraceTests", "Arquitectura.Tests.Notifications.LoggingBehaviorAlertTests" }),
    "notification-durable-consumer" => ("Modules/Notifications/Modules.Notifications.Infrastructure",
        new[] { "Jobs/LabNotificationOutboxConsumer.cs" }, new[] { "Arquitectura.Tests.Modules.OrganizationInboxTests" }),
    "notification-repository-contract" => ("Modules/Notifications/Modules.Notifications.Infrastructure",
        new[] { "Persistence/OrganizationNotificationRepository.cs" }, new[] { "Arquitectura.Tests.Persistence.OrganizationNotificationRepositoryTests" }),
    "auth-user-repository" => ("Modules/Auth/Modules.Auth.Infrastructure",
        new[] { "Persistence/UserRepository.cs" }, new[] { "Arquitectura.Tests.Persistence.AccountTokenRepositoryTests", "Arquitectura.Tests.Persistence.OwnSessionRepositoryTests", "Arquitectura.Tests.Persistence.PasswordChangeRepositoryTests", "Arquitectura.Tests.Persistence.RepositoryFailureClassificationTests", "Arquitectura.Tests.Persistence.AuthUserRepositoryContractTests" }),
    "weather-repository-boundaries" => ("Modules/Weather/Modules.Weather.Infrastructure",
        new[] { "Persistence/WeatherForecastRepository.cs" },
        new[] { "Arquitectura.Tests.Persistence.WeatherRepositoryContractTests" }),
    "pdf-renderer-boundaries" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "Documents/PdfReportRenderer.cs" },
        new[] { "Arquitectura.Tests.Documents.PdfReportRendererTests" }),
    "organization-job-panel-repository" => ("Modules/Organizations/Modules.Organizations.Infrastructure",
        new[] { "Persistence/OrganizationJobPanelRepository.cs" },
        new[] { "Arquitectura.Tests.OrganizationJobs.OrganizationJobPanelRepositoryTests" }),
    "auth-account-recovery-worker" => ("Modules/Auth/Modules.Auth.Infrastructure",
        new[] { "Auth/AccountRecoveryWorker.cs" }, new[] { "Arquitectura.Tests.Modules.AccountRecoveryWorkerTests" }),
    "lab-request-outbox-delivery" => ("Modules/LabRequests/Modules.LabRequests.Infrastructure",
        new[] { "Jobs/LabRequestOutboxWorker.cs", "Jobs/LabRequestLocalReceiptConsumer.cs", "DependencyInjection/LabRequestsModuleExtensions.cs" },
        new[] { "Arquitectura.Tests.Modules.LabRequestOutboxWorkerTests" }),
    "mediator-diagnostics-boundaries" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "Behaviors/DiagnosticsBehavior.cs" },
        new[] { "Arquitectura.Tests.Mediator.DiagnosticsBehaviorTests" }),
    "host-audit-boundaries" => ("Arquitectura.Host",
        new[] { "Web/Middleware/AuditTrailMiddleware.cs" },
        new[] { "Arquitectura.Tests.Host.HostAuditBoundaryTests" }),
    "host-notification-jobs" => ("Arquitectura.Host",
        new[] { "Web/Notifications/BackgroundJobFailureAlertQueue.cs", "Web/Notifications/BackgroundJobJobLifecycleEventQueue.cs", "Web/Notifications/SendFailureAlertJob.cs", "Web/Notifications/SendJobLifecycleEventJob.cs", "Web/Notifications/JobLifecycleNotificationFilter.cs" },
        new[] { "Arquitectura.Tests.Notifications.BackgroundJobFailureAlertQueueTests", "Arquitectura.Tests.Notifications.SendFailureAlertJobTests", "Arquitectura.Tests.Notifications.BackgroundJobJobLifecycleEventQueueTests", "Arquitectura.Tests.Notifications.SendJobLifecycleEventJobTests", "Arquitectura.Tests.Notifications.JobLifecycleNotificationFilterTests" }),
    "contract-validation-composition" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "DependencyInjection/ContractValidationServiceCollectionExtensions.cs" },
        new[] { "Arquitectura.Tests.Mediator.CompositeContractConsumerTests" }),
    "mediator-sender-composition" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "Mediator/Sender.cs", "DependencyInjection/MediatorServiceCollectionExtensions.cs" },
        new[] { "Arquitectura.Tests.Mediator.SenderContractTests" }),
    "mediator-request-contracts" => ("BuildingBlocks/BuildingBlocks.Abstractions",
        new[] { "Mediator/IRequest.cs", "Mediator/IRequestHandler.cs", "Mediator/IPipelineBehavior.cs", "Mediator/ISender.cs", "Mediator/RequestError.cs", "Mediator/ResultRequestExtensions.cs", "Mediator/Unit.cs", "Mediator/PipelineMarkers.cs" },
        new[] { "Arquitectura.Tests.Host.RequestResultHttpResultsTests", "Arquitectura.Tests.Mediator.RequestMarkerContractTests" }),
    "organization-context-contracts" => ("Modules/Organizations/Modules.Organizations",
        new[] { "Features/OrganizationQueryHandlers.cs", "Contracts/OrganizationQueries.cs", "Persistence/IOrganizationRepository.cs" },
        new[] { "Arquitectura.Tests.Modules.OrganizationAccessTests" }),
    "job-scheduling-abstraction-contracts" => ("BuildingBlocks/BuildingBlocks.Abstractions",
        new[] { "Jobs/BackgroundJobEventExcludedAttribute.cs", "Jobs/BackgroundJobRetryAttribute.cs", "Jobs/DisableConcurrentJobExecutionAttribute.cs", "Jobs/IBackgroundJobQueue.cs", "Jobs/IRecurringJobScheduler.cs" },
        new[] { "Arquitectura.Tests.Jobs.JobsAbstractionTests", "Arquitectura.Tests.Jobs.JobAttributeContractTests" }),
    "shared-error-factory-contracts" => ("BuildingBlocks/BuildingBlocks.Abstractions",
        new[] { "Errors/CommonErrors.cs", "Errors/DocumentFileErrors.cs", "Errors/ImportErrors.cs", "Errors/PdfReportErrors.cs", "Errors/ScaledNumberErrors.cs" },
        new[] { "Arquitectura.Tests.Errors.SharedErrorFactoryContractTests" }),
    "datatable-wire-defaults" => ("Modules/DataTable/Modules.DataTable",
        new[] { "Contracts/DataTableQueryDtos.cs", "Contracts/DataTablePreferencesDtos.cs", "Contracts/DataTableViewDtos.cs" },
        new[] { "Arquitectura.Tests.Modules.DataTableGridDataTests", "Arquitectura.Tests.Modules.DataTablePreferencesTests", "Arquitectura.Tests.Modules.DataTableViewsTests", "Arquitectura.Tests.Modules.DataTableWireDefaultTests" }),
    "document-metadata-policy" => ("BuildingBlocks/BuildingBlocks.Abstractions",
        new[] { "Documents/IPrivateDocumentFileStore.cs" },
        new[] { "Arquitectura.Tests.Documents.DocumentMetadataPolicyTests" }),
    "identity-access-abstractions" => ("BuildingBlocks/BuildingBlocks.Abstractions",
        new[] { "Identity/ICurrentUser.cs", "Identity/IOrganizationAccess.cs", "Identity/IOrganizationPermissionAccess.cs" },
        new[] { "Arquitectura.Tests.Modules.OrganizationAccessTests", "Arquitectura.Tests.Modules.OrganizationRbacTests", "Arquitectura.Tests.Identity.IdentityAccessContractTests" }),
    "datatable-definition-provider-contracts" => ("Modules/DataTable/Modules.DataTable",
        new[] { "Contracts/DataTableDefinitionDtos.cs", "Contracts/DataTableLimits.cs", "Providers/IGridDataProvider.cs", "Providers/IGridDataProviderRegistry.cs" },
        new[] { "Arquitectura.Tests.Modules.DataTableDefinitionTests", "Arquitectura.Tests.Modules.DataTableValidatorBoundaryTests", "Arquitectura.Tests.Modules.DataTableGridDataTests" }),
    "authorized-document-read-contracts" => ("BuildingBlocks/BuildingBlocks.Abstractions",
        new[] { "Documents/IAuthorizedDocumentReader.cs", "Requests/IAuthorizedLabRequestReportReader.cs" },
        new[] { "Arquitectura.Tests.Documents.DocumentServiceTests", "Arquitectura.Tests.Documents.PdfReportSourceReaderTests" }),
    "datatable-export-worker-execution" => ("Modules/DataTable/Modules.DataTable.Infrastructure",
        new[] { "Jobs/DataTableExportJob.cs" },
        new[] { "Arquitectura.Tests.Modules.DataTableExportContractTests", "Arquitectura.Tests.Modules.DataTableExportWorkerContractTests", "Arquitectura.Tests.Modules.LabRequestScopedExportWorkerContractTests", "Arquitectura.Tests.Modules.DataTableExportMemoryExecutionTests" }),
    "datatable-export-port-contracts" => ("Modules/DataTable/Modules.DataTable",
        new[] { "Errors/DataTableErrors.cs", "Persistence/ExportModels.cs", "Persistence/IDataTableRepository.cs", "Persistence/IExportFileStorage.cs", "Jobs/IExportJobQueue.cs" },
        new[] { "Arquitectura.Tests.Modules.DataTableExportContractTests", "Arquitectura.Tests.Modules.LabRequestScopedExportContractTests" }),
    "notification-event-contracts" => ("BuildingBlocks/BuildingBlocks.Abstractions",
        new[] { "Jobs/LabRequestOutboxEvent.cs", "Notifications/FailureAlert.cs", "Notifications/JobLifecycleEvent.cs" },
        new[] { "Arquitectura.Tests.Modules.OrganizationInboxTests", "Arquitectura.Tests.Notifications.EmailTemplateRendererTests", "Arquitectura.Tests.Notifications.JobLifecycleEmailTests" }),
    "documents-output-contracts" => ("Modules/Documents/Modules.Documents",
        new[] { "Contracts/DocumentContracts.cs", "Contracts/PdfReportJobContracts.cs", "Errors/DocumentErrors.cs", "Persistence/IDocumentRepository.cs", "Persistence/IPdfReportJobRepository.cs" },
        new[] { "Arquitectura.Tests.Documents.DocumentServiceTests", "Arquitectura.Tests.Documents.PdfReportJobServiceTests" }),
    "persistence-cache-port-contracts" => ("BuildingBlocks/BuildingBlocks.Abstractions",
        new[] { "Caching/IDistributedCacheService.cs", "Persistence/IDbConnectionFactory.cs" },
        new[] { "Arquitectura.Tests.Caching.RedisCacheServiceTests", "Arquitectura.Tests.Caching.RedisCacheFailureBoundaryTests", "Arquitectura.Tests.Persistence.UnitOfWorkBoundaryTests", "Arquitectura.Tests.Persistence.DbConnectionFactoryTests", "Arquitectura.Tests.Persistence.InfrastructurePortOptionsTests" }),
    "host-correlation-middleware" => ("Arquitectura.Host",
        new[] { "Web/Middleware/CorrelationIdMiddleware.cs" },
        new[] { "Arquitectura.Tests.Host.CorrelationIdMiddlewareTests" }),
    "document-scope-capability-contracts" => ("BuildingBlocks/BuildingBlocks.Abstractions",
        new[] { "Documents/IDocumentTraceScope.cs", "Jobs/IPdfReportJobScope.cs" },
        new[] { "Arquitectura.Tests.Persistence.LabRequestTraceRepositoryTests", "Arquitectura.Tests.Documents.DocumentScopeCapabilityTests" }),
    "weather-wire-cache-contracts" => ("Modules/Weather/Modules.Weather",
        new[] { "Contracts/WeatherCommands.cs", "Contracts/WeatherDtos.cs", "Contracts/WeatherQueries.cs",
            "Errors/WeatherErrors.cs", "Persistence/IWeatherForecastRepository.cs" },
        new[] { "Arquitectura.Tests.Modules.WeatherForecastHandlerTests", "Arquitectura.Tests.Modules.WeatherForecastMapperTests", "Arquitectura.Tests.Modules.WeatherWireContractTests" }),
    "organization-settings-series-contracts" => ("Modules/Organizations/Modules.Organizations",
        new[] { "Contracts/OrganizationSettingsContracts.cs", "Contracts/DocumentSeriesContracts.cs", "Errors/OrganizationSettingsErrors.cs", "Errors/DocumentSeriesErrors.cs", "Persistence/IOrganizationSettingsRepository.cs", "Persistence/IDocumentSeriesRepository.cs" },
        new[] { "Arquitectura.Tests.Modules.OrganizationSettingsTests", "Arquitectura.Tests.Modules.DocumentSeriesTests" }),
    "labrequest-lifecycle-contracts" => ("Modules/LabRequests/Modules.LabRequests",
        new[] { "Contracts/LabRequestSubmitContracts.cs", "Contracts/LabRequestTransitionContracts.cs", "Contracts/LabRequestAuditContracts.cs", "Persistence/ILabRequestSubmissionRepository.cs", "Persistence/ILabRequestTransitionRepository.cs" },
        new[] { "Arquitectura.Tests.Modules.LabRequestSubmissionTests", "Arquitectura.Tests.Modules.LabRequestTransitionTests", "Arquitectura.Tests.Modules.LabRequestHistoryTests" }),
    "documents-composition-scope" => ("Modules/Documents/Modules.Documents.Infrastructure",
        new[] { "DependencyInjection/DocumentsModuleExtensions.cs", "Jobs/PdfReportJobScope.cs", "Persistence/DocumentTraceScope.cs" },
        new[] { "Arquitectura.Tests.Documents.DocumentsCompositionTests" }),
    "global-exception-handler-rfc9457" => ("Arquitectura.Host",
        new[] { "Web/Middleware/GlobalExceptionHandler.cs" },
        new[] { "Arquitectura.Tests.Host.GlobalExceptionHandlerTests" }),
    "organization-work-context-records" => ("Modules/Organizations/Modules.Organizations",
        new[] { "Contracts/WorkContextContracts.cs", "Persistence/IWorkContextRepository.cs" },
        new[] { "Arquitectura.Tests.Modules.WorkContextRecordContractTests" }),
    "weather-composition-registration" => ("Modules/Weather/Modules.Weather.Infrastructure",
        new[] { "DependencyInjection/WeatherModuleExtensions.cs" },
        new[] { "Arquitectura.Tests.Modules.WeatherModuleRegistrationTests" }),
    "notification-noop-contracts" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "Notifications/NullFailureAlertQueue.cs", "Notifications/NullJobLifecycleEventQueue.cs", "Notifications/IEmailSender.cs" }, new[] { "Arquitectura.Tests.Notifications.NotificationNoopContractTests" }),
    "document-infrastructure-data-contracts" => ("BuildingBlocks/BuildingBlocks.Infrastructure",
        new[] { "Documents/PdfReport.cs", "Documents/PrivateDocumentStorageOptions.cs" },
        new[] { "Arquitectura.Tests.Documents.DocumentInfrastructureDataContractTests" }),
    "labrequest-record-contracts" => ("Modules/LabRequests/Modules.LabRequests",
        new[] { "Contracts/LabRequestContracts.cs", "Contracts/LabRequestTraceContracts.cs" },
        new[] { "Arquitectura.Tests.Modules.LabRequestRecordContractTests" }),
    "labrequest-error-factory-contracts" => ("Modules/LabRequests/Modules.LabRequests",
        new[] { "Errors/LabCustomFieldErrors.cs", "Errors/LabRequestOutboxErrors.cs" }, new[] { "Arquitectura.Tests.Modules.LabRequestErrorFactoryContractTests" }),
    "notification-wire-record-contracts" => ("Modules/Notifications/Modules.Notifications",
        new[] { "Contracts/NotificationContracts.cs" }, new[] { "Arquitectura.Tests.Notifications.NotificationWireContractTests" }),
    "organization-job-records" => ("Modules/Organizations/Modules.Organizations",
        new[] { "Contracts/OrganizationJobContracts.cs" },
        new[] { "Arquitectura.Tests.OrganizationJobs.OrganizationJobRecordContractTests" }),
    "organization-job-panel-composition" => ("Modules/Organizations/Modules.Organizations.Infrastructure",
        new[] { "DependencyInjection/OrganizationJobPanelModuleExtensions.cs", "DependencyInjection/OrganizationJobPanelOptions.cs" },
        new[] { "Arquitectura.Tests.Host.OrganizationJobPanelDescriptorContractTests" }),
    "weather-scheduler-contract" => ("Modules/Weather/Modules.Weather.Infrastructure",
        new[] { "Jobs/WeatherForecastJobs.cs" }, new[] { "Arquitectura.Tests.Jobs.WeatherScheduleContractTests" }),
    _ => throw new ArgumentException("Unknown mutation shard")
};
if (File.ReadAllText(Path.Combine(output, "scope.txt")).Trim() != scope)
    throw new InvalidDataException("Scope evidence does not match the selected shard");
var expectedRoot = Path.GetFullPath(projectDirectory, Path.GetFullPath(args[2]));
// Import core has two distinct scoped files with the same basename. Use the
// exact relative path for this scope only; preserve historical keys elsewhere.
string FileKey(string path) => scope == "lab-request-import-core" ? path : Path.GetFileName(path);
var files = relativeFiles.Select(FileKey).ToArray();
// Only #440 has one documented recursive-operator runtime mutant. Other shards retain
// the existing exact status vocabulary and reject any unexpected RuntimeError.
string[] statuses = scope == "abstractions-domain"
    ? ["Killed", "Survived", "Timeout", "NoCoverage", "CompileError", "Ignored", "RuntimeError"]
    : ["Killed", "Survived", "Timeout", "NoCoverage", "CompileError", "Ignored"];

// Run exactly the unmutated class(es) with the unchanged xUnit/MTP runner.
var baselinePath = Path.Combine(output, "baseline");
var xml = Directory.GetFiles(baselinePath, "*.xml", SearchOption.AllDirectories);
if (xml.Length != testClasses.Length)
    throw new InvalidDataException("Expected exactly one xUnit XML report per baseline class");
var baselineCounts = testClasses.ToDictionary(testClass => testClass, _ => 0);
var tests = new HashSet<(string Class, string Name)>();
foreach (var path in xml)
{
    var expectedClass = Path.GetFileName(Path.GetDirectoryName(path));
    if (expectedClass is null || !baselineCounts.ContainsKey(expectedClass) || baselineCounts[expectedClass] != 0)
        throw new InvalidDataException("Unexpected or duplicate baseline class directory");
    foreach (var test in XDocument.Load(path).Descendants("test"))
    {
        var name = (string?)test.Attribute("name");
        if ((string?)test.Attribute("type") != expectedClass || (string?)test.Attribute("result") != "Pass"
            || string.IsNullOrEmpty(name) || !tests.Add((expectedClass, name)))
            throw new InvalidDataException("Baseline must contain only unique passing cases of the selected class");
        baselineCounts[expectedClass]++;
    }
}
if (baselineCounts.Values.Any(count => count == 0))
    throw new InvalidDataException("One or more selected baseline classes did not run");

// Revalidate the unchanged Auth target sets against the real clock boundaries.
if (scope == "auth-sessions" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 4, 6, 8, 2, 1, 7, 15 }))
    throw new InvalidDataException("Auth sessions baseline differs from the 43 expected test cases");
if (scope == "auth-declarations" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 4, 7, 8, 1, 2, 15 }))
    throw new InvalidDataException("Auth declarations baseline differs from the 37 expected test cases");

// #325 revalidation: exact original tests and real Workflow Activity cases.
if (scope == "lab-request-workflow" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 11, 16, 12 }))
    throw new InvalidDataException("Workflow revalidation baseline differs from the 39 expected test cases");

// Verify the exact selected export contract pass count per class.
if (scope == "datatable-export-contract" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 57, 16, 11, 7, 12, 1, 2, 12 }))
    throw new InvalidDataException("Export contract baseline differs from the 118 expected test cases");

// #337A exact observed source inventory; do not silently collapse test cases.
if (scope == "datatable-validators" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 9, 48, 33, 50, 57, 1, 10 }))
    throw new InvalidDataException("DataTable validator baseline differs from the 208 expected test cases");

// Exact selected class counts for the scoped service and query-rules proof.
if (scope == "datatable-scoped-query-service" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 41, 16 }))
    throw new InvalidDataException("Scoped query/service baseline differs from the 57 expected test cases");

// Exact selected class counts for the query caching proof.
if (scope == "query-caching" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 9, 15 }))
    throw new InvalidDataException("Query caching baseline differs from the 24 expected test cases");

// Fixed Documents core proof: ten retained cases plus two boundary tests.
if (scope == "documents-service" && baselineCounts[testClasses[0]] != 12)
    throw new InvalidDataException("Documents service baseline differs from the 12 expected test cases");

// #433 exact fixed service and generated error contract baseline.
if (scope == "pdf-report-jobs" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 8 }))
    throw new InvalidDataException("PDF report service baseline differs from the 8 expected test cases");

// Exact selected class count for pure SQL error classification.
if (scope == "sql-error-classification" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 64 }))
    throw new InvalidDataException("SQL error classification baseline differs from the 64 expected test cases");

// #440 exact fixed entity, audit, specification and paging baseline.
if (scope == "abstractions-domain" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 6, 3, 6, 7 }))
    throw new InvalidDataException("Abstractions domain baseline differs from the 22 expected test cases");

// #328 clock revalidation preserves the exact four historical class scopes.
if (scope == "weather-core" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 12, 15, 5, 1 }))
    throw new InvalidDataException("Weather core baseline differs from the 33 expected test cases");

// #474 fixed import scope with 30 retained cases and 3 direct boundary cases.
if (scope == "lab-request-import-core" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 33 }))
    throw new InvalidDataException("Lab request import core baseline differs from the 33 expected test cases");

// Verify the exact selected inbox contract pass count.
if (scope == "organization-inbox" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 13 }))
    throw new InvalidDataException("Organization inbox baseline differs from the 13 expected test cases");

// Cache invalidation: exact three direct unit test cases.
if (scope == "cache-invalidation" && baselineCounts[testClasses[0]] != 3)
    throw new InvalidDataException("Cache invalidation baseline differs from the 3 expected test cases");

// Mediator resilience: exact sixteen direct contract cases.
if (scope == "mediator-resilience" && baselineCounts[testClasses[0]] != 16)
    throw new InvalidDataException("Mediator resilience baseline differs from the 16 expected test cases");

// Strict seven-class baseline for direct Host security boundaries (#475).
if (scope == "host-security-boundaries" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 32, 4, 4, 16, 3, 17, 24 }))
    throw new InvalidDataException("Host security boundary baseline differs from the 100 expected test cases");

// Exact selected class counts for seven isolated mutation scopes (#506–#512).
if (scope == "auth-infrastructure-issuance" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 15, 11 }))
    throw new InvalidDataException("Auth infrastructure issuance baseline differs from the 26 expected test cases");

if (scope == "datatable-access-policy" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 7, 41 }))
    throw new InvalidDataException("DataTable access policy baseline differs from the 48 expected test cases");

if (scope == "jobs-adapters-registration" && baselineCounts[testClasses[0]] != 13)
    throw new InvalidDataException("Jobs adapter baseline differs from the thirteen expected test cases");

if (scope == "notification-transport-security" && baselineCounts[testClasses[0]] != 10)
    throw new InvalidDataException("Notification transport baseline differs from the ten expected test cases");

if (scope == "email-notification-rendering" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 5, 5, 3, 3, 5 }))
    throw new InvalidDataException("Email notification rendering baseline differs from the 21 expected test cases");

if (scope == "lab-custom-field-boundaries" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 6, 4 }))
    throw new InvalidDataException("Custom field boundary baseline differs from the ten expected test cases");

if (scope == "organization-repository-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 80, 2, 2, 32 }))
    throw new InvalidDataException("Organization repository baseline differs from the 116 expected test cases");

// Strict synthetic Redis and SQL object boundary contracts (#518).
if (scope == "infra-cache-persistence" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 4, 11, 7, 2 }))
    throw new InvalidDataException("Infrastructure cache/persistence baseline differs from the 24 expected test cases");

// Infra health checks: exact thirteen pure cases, excluding gated live readiness.
if (scope == "infra-health-checks" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 9, 3, 1 }))
    throw new InvalidDataException("Infra health-check baseline differs from the 13 expected pure test cases");

// Exact selected baseline for scripted SQL provider and projection contracts.
if (scope == "datatable-sql-provider-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 19, 37 }))
    throw new InvalidDataException("DataTable SQL provider baseline differs from the 56 expected test cases");

// Exact pure import stream and package boundaries (#519).
if (scope == "import-stream-guard" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 35, 24 }))
    throw new InvalidDataException("Import stream guard baseline differs from the 59 expected test cases");

if (scope == "documents-durability" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 8, 4, 6, 10, 1 }))
    throw new InvalidDataException("Documents durability baseline differs from the 29 expected direct test cases");

if (scope == "lab-request-workflow-persistence" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 1, 18, 17, 4 }))
    throw new InvalidDataException("Workflow persistence baseline differs from the 40 expected test cases");

if (scope == "host-jobs-state-boundaries" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 5, 10, 4 }))
    throw new InvalidDataException("Host jobs state baseline differs from the 19 expected test cases");

if (scope == "labrequest-projection-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 24, 1, 3, 4, 10, 12, 2 }))
    throw new InvalidDataException("Laboratory request projection baseline differs from the 56 expected test cases");

if (scope == "datatable-export-composition-repository" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 21, 37, 12 }))
    throw new InvalidDataException("DataTable export composition baseline differs from the 70 expected test cases");

if (scope == "labrequest-import-reader" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 33 }))
    throw new InvalidDataException("Laboratory request import persistence baseline differs from the 33 expected test cases");

if (scope == "labrequest-import-repository" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 20 }))
    throw new InvalidDataException("Laboratory request import persistence baseline differs from the 20 expected test cases");

if (scope == "host-http-defense-boundaries" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 11, 17 }))
    throw new InvalidDataException("Host HTTP defense baseline differs from the 28 expected test cases");

if (scope == "infra-observability-safety" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 13, 13 }))
    throw new InvalidDataException("Infra observability safety baseline differs from the 26 expected test cases");

if (scope == "notification-durable-consumer" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 13 }))
    throw new InvalidDataException("Notification infrastructure baseline differs from the 13 expected test cases");

if (scope == "notification-repository-contract" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 15 }))
    throw new InvalidDataException("Notification infrastructure baseline differs from the 15 expected test cases");

if (scope == "auth-user-repository" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 2, 2, 2, 6, 8 }))
    throw new InvalidDataException("Auth user repository baseline differs from the 20 expected test cases");

if (scope == "weather-repository-boundaries" && baselineCounts[testClasses[0]] != 20)
    throw new InvalidDataException("Weather repository baseline differs from the twenty expected test cases");

if (scope == "pdf-renderer-boundaries" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 33 }))
    throw new InvalidDataException("PDF renderer baseline differs from the 33 expected pure cases");

if (scope == "organization-job-panel-repository" && baselineCounts[testClasses[0]] != 12)
    throw new InvalidDataException("Organization job panel repository baseline differs from the 12 expected test cases");

if (scope == "auth-account-recovery-worker" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 8 }))
    throw new InvalidDataException("Synthetic account recovery worker baseline differs from the 8 expected test cases");

if (scope == "lab-request-outbox-delivery" && baselineCounts[testClasses[0]] != 23)
    throw new InvalidDataException("Lab request outbox delivery baseline differs from the 23 expected test cases");

if (scope == "mediator-diagnostics-boundaries" && baselineCounts[testClasses[0]] != 3)
    throw new InvalidDataException("Mediator diagnostics baseline differs from the three expected direct test cases");

if (scope == "host-audit-boundaries" && baselineCounts[testClasses[0]] != 18)
    throw new InvalidDataException("Host audit baseline differs from the eighteen expected direct test cases");

if (scope == "host-notification-jobs" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 4, 4, 5, 4, 6 }))
    throw new InvalidDataException("Host notification jobs baseline differs from the 23 expected test cases");

if (scope == "contract-validation-composition" && baselineCounts[testClasses[0]] != 7)
    throw new InvalidDataException("Contract validation composition baseline differs from the 7 expected test cases");

if (scope == "mediator-sender-composition" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 5 }))
    throw new InvalidDataException("Sender composition baseline differs from the 5 expected test cases");

if (scope == "mediator-request-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 10, 1 }))
    throw new InvalidDataException("Mediator request contracts baseline differs from the 11 expected test cases");

if (scope == "organization-context-contracts" && baselineCounts[testClasses[0]] != 10)
    throw new InvalidDataException("Organization context contracts baseline differs from the 10 expected test cases");

if (scope == "job-scheduling-abstraction-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 13, 2 }))
    throw new InvalidDataException("Job abstraction contracts baseline differs from the 15 expected test cases");

if (scope == "shared-error-factory-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 5 }))
    throw new InvalidDataException("Shared error factories baseline differs from the 5 expected test cases");

if (scope == "datatable-wire-defaults" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 19, 33, 50, 3 }))
    throw new InvalidDataException("DataTable wire default baseline differs from the 105 expected test cases");

if (scope == "document-metadata-policy" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 18 }))
    throw new InvalidDataException("Document metadata baseline differs from the 18 expected test cases");

if (scope == "identity-access-abstractions" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 10, 30, 2 }))
    throw new InvalidDataException("Identity access baseline differs from the 42 expected test cases");

if (scope == "datatable-definition-provider-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 9, 10, 19 }))
    throw new InvalidDataException("DataTable definition/provider baseline differs from the 38 expected test cases");

if (scope == "authorized-document-read-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 12, 2 }))
    throw new InvalidDataException("Authorized document read baseline differs from the 14 expected test cases");

if (scope == "datatable-export-worker-execution" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 57, 2, 7, 20 }))
    throw new InvalidDataException("Export worker execution baseline differs from the 86 expected pure cases");

if (scope == "datatable-export-port-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 57, 16 }))
    throw new InvalidDataException("DataTable export port baseline differs from the 73 expected test cases");

if (scope == "notification-event-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 13, 5, 3 }))
    throw new InvalidDataException("Notification event contracts baseline differs from the 21 expected test cases");

if (scope == "documents-output-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 12, 8 }))
    throw new InvalidDataException("Documents output contract baseline differs from the 20 expected test cases");

if (scope == "persistence-cache-port-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 4, 11, 7, 2, 1 }))
    throw new InvalidDataException("Persistence and cache port baseline differs from the 25 expected test cases");

if (scope == "host-correlation-middleware" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 6 }))
    throw new InvalidDataException("Correlation middleware baseline differs from the six expected direct cases");

if (scope == "document-scope-capability-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 12, 1 }))
    throw new InvalidDataException("Document scope capability baseline differs from the 13 expected test cases");

if (scope == "weather-wire-cache-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 15, 5, 2 }))
    throw new InvalidDataException("Weather wire/cache baseline differs from the 22 expected test cases");

if (scope == "organization-settings-series-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 4, 24 }))
    throw new InvalidDataException("Organization settings and series contract baseline differs from the 28 expected test cases");

if (scope == "labrequest-lifecycle-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 11, 16, 3 }))
    throw new InvalidDataException("Laboratory request lifecycle contracts baseline differs from the 30 expected test cases");

if (scope == "documents-composition-scope" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 6 }))
    throw new InvalidDataException("Documents composition baseline differs from the six expected direct cases");

if (scope == "global-exception-handler-rfc9457" && baselineCounts[testClasses[0]] != 11)
    throw new InvalidDataException("Corrected RFC 9457 handler baseline differs from the eleven expected direct test cases");

if (scope == "organization-work-context-records" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 3 }))
    throw new InvalidDataException("Organization work context record baseline differs from the three expected direct test cases");

if (scope == "weather-composition-registration" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 7 }))
    throw new InvalidDataException("Weather composition baseline differs from the 7 direct test cases");

if (scope == "notification-noop-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 3 }))
    throw new InvalidDataException("Notification no-op baseline differs from the 3 expected test cases");

if (scope == "document-infrastructure-data-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 4 }))
    throw new InvalidDataException("Document infrastructure data baseline differs from the four expected cases");

if (scope == "labrequest-record-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 5 }))
    throw new InvalidDataException("Laboratory request record baseline differs from the five expected direct test cases");

if (scope == "labrequest-error-factory-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 2 }))
    throw new InvalidDataException("Laboratory request error contracts baseline differs from the 2 expected test cases");

if (scope == "notification-wire-record-contracts" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 2 }))
    throw new InvalidDataException("Notification record contract baseline differs from the 2 expected test cases");

if (scope == "organization-job-records" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 2 }))
    throw new InvalidDataException("Organization job record baseline differs from the two expected direct test cases");

if (scope == "organization-job-panel-composition" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 2 }))
    throw new InvalidDataException("Organization job panel composition baseline differs from the two existing direct cases");

if (scope == "weather-scheduler-contract" && !testClasses.Select(testClass => baselineCounts[testClass]).SequenceEqual(new[] { 1 }))
    throw new InvalidDataException("Weather scheduler baseline differs from the 1 expected test case");

// 5.2.0 logs the Stryker-side filter applied to xUnit v3 discovered tests.
// Do not claim focused execution if the runner silently selected all tests or none.
var log = File.ReadAllText(Path.Combine(output, "stryker-run.log"));
var selected = Regex.Matches(log, @"test-case-filter selected (?<selected>\d+) of (?<total>\d+) tests in .*Arquitectura\.Tests\.dll", RegexOptions.None, TimeSpan.FromSeconds(1));
if (selected.Count == 0 || selected.Any(match =>
    int.Parse(match.Groups["selected"].Value) != tests.Count ||
    int.Parse(match.Groups["total"].Value) <= tests.Count))
    throw new InvalidDataException($"Cannot verify Stryker selected exactly {tests.Count} baseline test cases");

var reportPath = Directory.GetFiles(Path.Combine(output, "mutations"), "mutation-report.json", SearchOption.AllDirectories).Single();
var htmlPath = Directory.GetFiles(Path.Combine(output, "mutations"), "mutation-report.html", SearchOption.AllDirectories).Single();
if (new FileInfo(htmlPath).Length == 0)
    throw new InvalidDataException("Empty HTML mutation report");
using var report = JsonDocument.Parse(File.ReadAllText(reportPath));
var reportedRoot = report.RootElement.GetProperty("projectRoot").GetString();
if (reportedRoot is null || Path.GetFullPath(reportedRoot) != expectedRoot)
    throw new InvalidDataException("Mutation report project root does not match selected project");
var expectedPaths = relativeFiles.ToHashSet(StringComparer.Ordinal);
var observedPaths = new HashSet<string>(StringComparer.Ordinal);
var counts = statuses.ToDictionary(status => status, _ => 0);
var perFile = files.ToDictionary(file => file, _ => statuses.ToDictionary(status => status, _ => 0));
var examples = new Dictionary<string, object>();
var validatedRuntimeErrors = 0;
foreach (var entry in report.RootElement.GetProperty("files").EnumerateObject())
{
    var path = Path.GetRelativePath(expectedRoot, Path.GetFullPath(entry.Name)).Replace('\\', '/');
    if (path == ".." || path.StartsWith("../", StringComparison.Ordinal) || !File.Exists(Path.Combine(expectedRoot, path)))
        throw new InvalidDataException("Mutation report escaped the exact project root: " + entry.Name);
    var inScope = expectedPaths.Contains(path);
    if (inScope && !observedPaths.Add(path))
        throw new InvalidDataException("Duplicate scoped report file: " + path);
    if (!entry.Value.TryGetProperty("mutants", out var mutants) || mutants.ValueKind != JsonValueKind.Array)
        throw new InvalidDataException("Missing mutants array: " + path);
    var file = FileKey(path);
    foreach (var mutant in mutants.EnumerateArray())
    {
        var status = mutant.GetProperty("status").GetString() ?? "";
        if (!counts.ContainsKey(status)) throw new InvalidDataException("Unexpected or unfinished mutant status: " + status);
        if (!inScope)
        {
            if (status != "Ignored") throw new InvalidDataException("Mutation escaped scoped files: " + entry.Name);
            continue;
        }
        if (status == "RuntimeError")
        {
            // V1 #85 replaces the inner equality in operator != with the same operator,
            // recursively invoking itself. Never credit this crashed test host as killed.
            var location = mutant.GetProperty("location");
            var start = location.GetProperty("start");
            var end = location.GetProperty("end");
            const string originalLine = "    public static bool operator !=(Entity? left, Entity? right) => !(left == right);";
            var sourceLine = File.ReadLines(Path.Combine(expectedRoot, path)).Skip(56).FirstOrDefault();
            var reportLine = entry.Value.GetProperty("source").GetString()?.Split('\n').ElementAtOrDefault(56)?.TrimEnd('\r');
            // Require both retries of the same host, then the explicit runtime-error line
            // and the precise mutant's equality run. A different crash is not accepted.
            var repeatedCrash = Regex.IsMatch(log,
                @"MtpRunner-(?<runner>\d+): Test run for Arquitectura\.Tests\.dll failed on attempt 1/2; discarding crashed server.*?MtpRunner-\k<runner>: Test run for Arquitectura\.Tests\.dll failed on attempt 2/2; discarding crashed server.*?MtpRunner-\k<runner>: A test host crashed during this run; reporting a runtime error for the affected mutant\(s\)\.\r?\n[^\r\n]*Test run for 85: Equality mutation",
                RegexOptions.Singleline, TimeSpan.FromSeconds(1));
            if (scope != "abstractions-domain" || path != "Domain/Entity.cs" || validatedRuntimeErrors != 0
                || mutant.GetProperty("id").GetString() != "85" || mutant.GetProperty("mutatorName").GetString() != "Equality mutation"
                || mutant.GetProperty("replacement").GetString() != "left != right"
                || mutant.GetProperty("statusReason").GetString() != "The test host crashed or became unreachable while testing this mutant"
                || mutant.GetProperty("static").GetBoolean() || mutant.GetProperty("killedBy").GetArrayLength() != 0
                || mutant.GetProperty("coveredBy").GetArrayLength() == 0
                || start.GetProperty("line").GetInt32() != 57 || start.GetProperty("column").GetInt32() != 70
                || end.GetProperty("line").GetInt32() != 57 || end.GetProperty("column").GetInt32() != 83
                || sourceLine != originalLine || reportLine != originalLine || originalLine[69..82] != "left == right" || !repeatedCrash)
                throw new InvalidDataException("RuntimeError does not match the documented recursive Entity operator mutant");
            validatedRuntimeErrors++;
        }
        counts[status]++;
        perFile[file][status]++;
        if (status is "Killed" or "Survived")
        {
            examples.TryAdd(status + ":" + file, new
            {
                file,
                id = mutant.GetProperty("id").GetString(),
                line = mutant.GetProperty("location").GetProperty("start").GetProperty("line").GetInt32(),
                replacement = mutant.GetProperty("replacement").GetString(),
                mutator = mutant.GetProperty("mutatorName").GetString()
            });
        }
    }
}
if (!expectedPaths.SetEquals(observedPaths))
    throw new InvalidDataException("One or more scoped files are absent from the report");
if (scope == "abstractions-domain" && validatedRuntimeErrors != 1)
    throw new InvalidDataException("Expected exactly the documented recursive Entity operator RuntimeError");
// Preserve the proven numerics participation gate. For the new HTTP shard, a
// forwarding-only file may legitimately have no significant mutants; report
// zero honestly instead of guessing a score or dropping it from the ledger.
if (scope == "numerics" && (perFile.Values.Any(file => file.Where(kv => kv.Key is not "Ignored").Sum(kv => kv.Value) == 0)
    || counts["Killed"] == 0))
    throw new InvalidDataException("No real killed mutant or one of four numerics files did not participate");

var detected = counts["Killed"] + counts["Timeout"];
// Count the documented runtime error conservatively as a non-detected valid attempt.
var total = detected + counts["Survived"] + counts["NoCoverage"]
    + (counts.TryGetValue("RuntimeError", out var runtimeErrors) ? runtimeErrors : 0);
var summary = new
{
    source = File.ReadAllText(Path.Combine(output, "checkout.sha")).Trim(),
    tool = "dotnet-stryker 5.2.0",
    scope,
    scopeFiles = relativeFiles,
    baselineByClass = baselineCounts,
    baselineTests = tests.Count,
    strykerSelected = selected.Select(match => new
    {
        testCases = int.Parse(match.Groups["selected"].Value),
        discovered = int.Parse(match.Groups["total"].Value)
    }).Distinct().ToArray(),
    counts,
    perFile,
    score = total == 0 ? (double?)null : 100d * detected / total,
    examples
};
var options = new JsonSerializerOptions { WriteIndented = true };
var json = scope == "abstractions-domain"
    ? JsonSerializer.Serialize(new
    {
        summary.source, summary.tool, summary.scope, summary.scopeFiles, summary.baselineByClass,
        summary.baselineTests, summary.strykerSelected, summary.counts, summary.perFile, summary.score,
        summary.examples,
        scoreDefinition = "(Killed + Timeout) / (Killed + Timeout + Survived + NoCoverage + RuntimeError)"
    }, options)
    : JsonSerializer.Serialize(summary, options);
File.WriteAllText(Path.Combine(output, "mutation-summary.json"), json + Environment.NewLine);
Console.WriteLine(json);
