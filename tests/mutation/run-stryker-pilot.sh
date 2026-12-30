#!/usr/bin/env bash
# Development/CI-only fixed shards. Exact tool bundle exception #251/#310.
set -euo pipefail
test "${GITHUB_ACTIONS:-}" = true
test "${RUNNER_OS:-}" = Linux
test "${GITHUB_REPOSITORY:-}" = sergteje/Arquitectura
scope="${MUTATION_SCOPE:-numerics}"
case "$scope" in
  numerics)
    config=tests/mutation/stryker-config.json
    test_classes=(Arquitectura.Tests.Numerics.ScaledNumberTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Abstractions/Numerics/{Currency,Money,Quantity,ScaledInteger}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Numerics/ScaledNumberTests.cs)
    ;;
  http-results)
    config=tests/mutation/stryker-http-results.json
    test_classes=(Arquitectura.Tests.Host.ResultHttpResultsTests Arquitectura.Tests.Host.RequestResultHttpResultsTests)
    scope_files=(BuildingBlocks/BuildingBlocks.AspNetCore/{ResultStatus,ResultHttpResults,RequestResultHttpResults}.cs
      BuildingBlocks/BuildingBlocks.AspNetCore/BuildingBlocks.AspNetCore.csproj
      Arquitectura.Tests/Host/{ResultHttpResultsTests,RequestResultHttpResultsTests}.cs)
    ;;
  organizations-access)
    config=tests/mutation/stryker-organizations-access.json
    test_classes=(Arquitectura.Tests.Modules.OrganizationAccessTests Arquitectura.Tests.Modules.OrganizationRbacTests Arquitectura.Tests.Modules.WorkContextTests)
    scope_files=(Modules/Organizations/Modules.Organizations/Features/{OrganizationAccess,OrganizationRbac,OrganizationRbacHandlers,WorkContext}.cs
      Modules/Organizations/Modules.Organizations/Modules.Organizations.csproj
      Arquitectura.Tests/Modules/{OrganizationAccessTests,OrganizationRbacTests,WorkContextTests}.cs)
    ;;
  auth-credentials)
    config=tests/mutation/stryker-auth-credentials.json
    test_classes=(Arquitectura.Tests.Modules.PasswordHasherTests Arquitectura.Tests.Modules.LoginCommandHandlerTests
      Arquitectura.Tests.Modules.ChangePasswordCommandHandlerTests Arquitectura.Tests.Modules.AccountRecoveryHandlerTests)
    scope_files=(Modules/Auth/Modules.Auth/Features/Auth/PasswordHasher.cs
      Modules/Auth/Modules.Auth/Services/{RefreshTokenHash,AccountRecovery}.cs
      Modules/Auth/Modules.Auth/Modules.Auth.csproj
      Arquitectura.Tests/Modules/{PasswordHasherTests,LoginCommandHandlerTests,ChangePasswordCommandHandlerTests,AccountRecoveryHandlerTests}.cs)
    ;;
  auth-sessions)
    config=tests/mutation/stryker-auth-sessions.json
    test_classes=(Arquitectura.Tests.Modules.LoginCommandHandlerTests Arquitectura.Tests.Modules.ChangePasswordCommandHandlerTests
      Arquitectura.Tests.Modules.OwnSessionHandlerTests Arquitectura.Tests.Host.PasswordChangeBoundaryTests Arquitectura.Tests.Host.OwnSessionEndpointTests
      Arquitectura.Tests.Modules.RegisterLogoutCommandHandlerTests Arquitectura.Tests.Modules.AuthClockTests)
    scope_files=(Modules/Auth/Modules.Auth/Features/Auth/Handlers/{AuthHandlers,OwnSessionHandlers}.cs
      Modules/Auth/Modules.Auth/Modules.Auth.csproj
      Modules/Auth/Modules.Auth/Services/{IJwtTokenService,RefreshTokenHash}.cs
      Modules/Auth/Modules.Auth/Features/Auth/PasswordHasher.cs Modules/Auth/Modules.Auth/Domain/User.cs
      Modules/Auth/Modules.Auth/Errors/AuthErrors.cs Modules/Auth/Modules.Auth/Persistence/IUserRepository.cs
      Modules/Auth/Modules.Auth/Contracts/{AuthCommands,AuthDtos}.cs
      Modules/Auth/Modules.Auth.Infrastructure/Auth/JwtTokenService.cs
      Modules/Auth/Modules.Auth.Infrastructure/DependencyInjection/AuthModuleExtensions.cs
      Modules/Auth/Modules.Auth.Infrastructure/Modules.Auth.Infrastructure.csproj
      Arquitectura.Tests/Modules/{LoginCommandHandlerTests,ChangePasswordCommandHandlerTests,OwnSessionHandlerTests,RegisterLogoutCommandHandlerTests,AuthClockTests}.cs
      Arquitectura.Tests/Host/{PasswordChangeBoundaryTests,OwnSessionEndpointTests}.cs)
    ;;
  auth-recovery-validation)
    config=tests/mutation/stryker-auth-recovery-validation.json
    test_classes=(Arquitectura.Tests.Modules.AccountRecoveryHandlerTests Arquitectura.Tests.Mediator.ContractValidationGoldenTests
      Arquitectura.Tests.Host.AccountRecoveryEndpointTests Arquitectura.Tests.Host.PasswordChangeBoundaryTests
      Arquitectura.Tests.Host.OwnSessionEndpointTests Arquitectura.Tests.Host.IdentityCompositionTests
      Arquitectura.Tests.Modules.AuthContractValidatorTests)
    scope_files=(Modules/Auth/Modules.Auth/Features/Auth/Handlers/AccountRecoveryHandlers.cs
      Modules/Auth/Modules.Auth/Features/Auth/Validators/{AuthValidators,AccountRecoveryValidators,OwnSessionValidators}.cs
      Modules/Auth/Modules.Auth/Modules.Auth.csproj
      Arquitectura.Tests/Modules/{AccountRecoveryHandlerTests,AuthContractValidatorTests}.cs Arquitectura.Tests/Mediator/ContractValidationGoldenTests.cs
      Arquitectura.Tests/Host/{AccountRecoveryEndpointTests,PasswordChangeBoundaryTests,OwnSessionEndpointTests,IdentityCompositionTests}.cs)
    ;;
  lab-pricing-custom-fields)
    config=tests/mutation/stryker-lab-pricing-custom-fields.json
    test_classes=(Arquitectura.Tests.Numerics.LabRequestPricingTests Arquitectura.Tests.Modules.LabCustomFieldRulesTests
      Arquitectura.Tests.Persistence.LabRequestRepositoryContractTests Arquitectura.Tests.Persistence.LabCustomFieldRepositoryTests)
    scope_files=(Modules/LabRequests/Modules.LabRequests/Features/{LabRequestPricingRules,LabCustomFieldRules}.cs
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      Arquitectura.Tests/Numerics/LabRequestPricingTests.cs Arquitectura.Tests/Modules/LabCustomFieldRulesTests.cs
      Arquitectura.Tests/Persistence/{LabRequestRepositoryContractTests,LabCustomFieldRepositoryTests,LabRequestSqlFixture,RepositoryFailureClassificationTests}.cs)
    ;;
  auth-domain-contracts)
    config=tests/mutation/stryker-auth-domain-contracts.json
    test_classes=(Arquitectura.Tests.Modules.LoginCommandHandlerTests Arquitectura.Tests.Modules.RegisterLogoutCommandHandlerTests
      Arquitectura.Tests.Modules.ChangePasswordCommandHandlerTests Arquitectura.Tests.Modules.OwnSessionHandlerTests Arquitectura.Tests.Modules.AccountRecoveryHandlerTests
      Arquitectura.Tests.Host.AccountRecoveryEndpointTests Arquitectura.Tests.Host.OwnSessionEndpointTests Arquitectura.Tests.Host.PasswordChangeBoundaryTests)
    scope_files=(Modules/Auth/Modules.Auth/Contracts/{AccountRecoveryContracts,SessionManagementContracts}.cs
      Modules/Auth/Modules.Auth/Domain/User.cs Modules/Auth/Modules.Auth/Errors/AuthErrors.cs
      Modules/Auth/Modules.Auth/Modules.Auth.csproj
      Arquitectura.Tests/Modules/{LoginCommandHandlerTests,RegisterLogoutCommandHandlerTests,ChangePasswordCommandHandlerTests,OwnSessionHandlerTests,AccountRecoveryHandlerTests}.cs
      Arquitectura.Tests/Host/{AccountRecoveryEndpointTests,OwnSessionEndpointTests,PasswordChangeBoundaryTests}.cs)
    ;;
  lab-request-workflow)
    config=tests/mutation/stryker-lab-request-workflow.json
    test_classes=(Arquitectura.Tests.Modules.LabRequestSubmissionTests Arquitectura.Tests.Modules.LabRequestTransitionTests Arquitectura.Tests.Modules.LabRequestWorkflowActivityTests)
    scope_files=(Modules/LabRequests/Modules.LabRequests/Features/{LabRequestSubmission,LabRequestTransition}.cs
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      Arquitectura.Tests/Modules/{LabRequestSubmissionTests,LabRequestTransitionTests,LabRequestWorkflowActivityTests}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Behaviors/DiagnosticsBehavior.cs
      Arquitectura.Tests/packages.lock.json)
    ;;
  auth-declarations)
    config=tests/mutation/stryker-auth-declarations.json
    test_classes=(Arquitectura.Tests.Modules.LoginCommandHandlerTests Arquitectura.Tests.Modules.RegisterLogoutCommandHandlerTests Arquitectura.Tests.Modules.OwnSessionHandlerTests
      Arquitectura.Tests.Host.OwnSessionEndpointTests Arquitectura.Tests.Host.PasswordChangeBoundaryTests
      Arquitectura.Tests.Modules.AuthClockTests)
    scope_files=(Modules/Auth/Modules.Auth/Contracts/{AuthCommands,AuthDtos}.cs
      Modules/Auth/Modules.Auth/Persistence/IUserRepository.cs Modules/Auth/Modules.Auth/Services/IJwtTokenService.cs
      Modules/Auth/Modules.Auth/Properties/AssemblyInfo.cs Modules/Auth/Modules.Auth/Modules.Auth.csproj
      Modules/Auth/Modules.Auth/Features/Auth/Handlers/{AuthHandlers,OwnSessionHandlers}.cs
      Modules/Auth/Modules.Auth/Services/RefreshTokenHash.cs Modules/Auth/Modules.Auth/Features/Auth/PasswordHasher.cs
      Modules/Auth/Modules.Auth/Domain/User.cs Modules/Auth/Modules.Auth/Errors/AuthErrors.cs
      Modules/Auth/Modules.Auth.Infrastructure/Auth/JwtTokenService.cs
      Modules/Auth/Modules.Auth.Infrastructure/DependencyInjection/AuthModuleExtensions.cs
      Modules/Auth/Modules.Auth.Infrastructure/Modules.Auth.Infrastructure.csproj
      Arquitectura.Tests/Modules/{LoginCommandHandlerTests,RegisterLogoutCommandHandlerTests,OwnSessionHandlerTests,AuthClockTests}.cs
      Arquitectura.Tests/Host/{OwnSessionEndpointTests,PasswordChangeBoundaryTests}.cs)
    ;;
  lab-request-service-validation)
    config=tests/mutation/stryker-lab-request-service-validation.json
    test_classes=(Arquitectura.Tests.Modules.LabRequestTests Arquitectura.Tests.Modules.LabRequestHistoryTests
      Arquitectura.Tests.Modules.LabCustomFieldServiceTests Arquitectura.Tests.Modules.DocumentSeriesTests)
    scope_files=(Modules/LabRequests/Modules.LabRequests/Features/{LabRequestValidators,LabRequestService,LabRequestHandlers,LabRequestAuditHandlers}.cs
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      Arquitectura.Tests/Modules/{LabRequestTests,LabRequestHistoryTests,LabCustomFieldServiceTests,DocumentSeriesTests}.cs)
    ;;
  lab-request-import-core)
    config=tests/mutation/stryker-lab-request-import-core.json
    test_classes=(Arquitectura.Tests.Modules.LabRequestImportTests)
    scope_files=(Modules/LabRequests/Modules.LabRequests/Importing/{LabRequestImportService,LabRequestImportHandlers,LabRequestImportContracts,LabRequestImportErrors}.cs
      Modules/LabRequests/Modules.LabRequests/Contracts/LabRequestImportContracts.cs
      Modules/LabRequests/Modules.LabRequests/Errors/LabRequestErrors.cs
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      Modules/LabRequests/Modules.LabRequests.Infrastructure/Importing/LabRequestImportReader.cs
      Modules/LabRequests/Modules.LabRequests.Infrastructure/Modules.LabRequests.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Identity/{IOrganizationPermissionAccess,ICurrentUser}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/CommonErrors.cs
      Arquitectura.Tests/Modules/LabRequestImportTests.cs)
    ;;
  lab-request-trace)
    config=tests/mutation/stryker-lab-request-trace.json
    test_classes=(Arquitectura.Tests.Modules.LabRequestTraceTests)
    scope_files=(Modules/LabRequests/Modules.LabRequests/Features/LabRequestTrace.cs
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      Arquitectura.Tests/Modules/LabRequestTraceTests.cs)
    ;;
  weather-core)
    config=tests/mutation/stryker-weather-core.json
    test_classes=(Arquitectura.Tests.Modules.WeatherCommandValidatorTests Arquitectura.Tests.Modules.WeatherForecastHandlerTests
      Arquitectura.Tests.Modules.WeatherForecastMapperTests Arquitectura.Tests.Mediator.ContractValidationGoldenTests)
    scope_files=(Modules/Weather/Modules.Weather/Features/Weather/Validators/WeatherForecastValidators.cs
      Modules/Weather/Modules.Weather/Features/Weather/WeatherVersion.cs
      Modules/Weather/Modules.Weather/Features/Weather/Handlers/WeatherForecastHandlers.cs
      Modules/Weather/Modules.Weather/Features/Weather/Mapping/WeatherForecastMapper.cs
      Modules/Weather/Modules.Weather/Contracts/WeatherQueries.cs Modules/Weather/Modules.Weather/Modules.Weather.csproj
      Arquitectura.Tests/Modules/{WeatherCommandValidatorTests,WeatherForecastHandlerTests,WeatherForecastMapperTests}.cs
      Arquitectura.Tests/Mediator/ContractValidationGoldenTests.cs)
    ;;
  organizations-invitations)
    config=tests/mutation/stryker-organizations-invitations.json
    test_classes=(Arquitectura.Tests.Modules.OrganizationInvitationTests)
    scope_files=(Modules/Organizations/Modules.Organizations/Features/{OrganizationInvitations,OrganizationInvitationHandlers}.cs
      Modules/Organizations/Modules.Organizations/Contracts/OrganizationInvitationContracts.cs Modules/Organizations/Modules.Organizations/Modules.Organizations.csproj
      Arquitectura.Tests/Modules/OrganizationInvitationTests.cs)
    ;;
  organizations-settings-series)
    config=tests/mutation/stryker-organizations-settings-series.json
    test_classes=(Arquitectura.Tests.Modules.OrganizationSettingsTests Arquitectura.Tests.Modules.DocumentSeriesTests)
    scope_files=(Modules/Organizations/Modules.Organizations/Features/{OrganizationSettingsService,OrganizationSettingsHandlers,DocumentSeriesService}.cs
      Modules/Organizations/Modules.Organizations/Modules.Organizations.csproj
      Arquitectura.Tests/Modules/{OrganizationSettingsTests,DocumentSeriesTests}.cs)
    ;;
  organizations-job-panel)
    config=tests/mutation/stryker-organizations-job-panel.json
    test_classes=(Arquitectura.Tests.OrganizationJobs.OrganizationJobPanelTests)
    scope_files=(Modules/Organizations/Modules.Organizations/Features/OrganizationJobPanel.cs
      Modules/Organizations/Modules.Organizations/Errors/OrganizationJobErrors.cs Modules/Organizations/Modules.Organizations/Modules.Organizations.csproj
      Arquitectura.Tests/OrganizationJobs/OrganizationJobPanelTests.cs)
    ;;
  datatable-query-rules)
    config=tests/mutation/stryker-datatable-query-rules.json
    test_classes=(Arquitectura.Tests.Modules.DataTableGridDataTests Arquitectura.Tests.Modules.DataTableDataProbeTests Arquitectura.Tests.Modules.LabRequestScopedGridTests)
    scope_files=(Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableQueryRules.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableGroupByRules.cs
      Modules/DataTable/Modules.DataTable/Contracts/GroupByJsonConverter.cs
      Modules/DataTable/Modules.DataTable/Modules.DataTable.csproj
      Arquitectura.Tests/Modules/{DataTableGridDataTests,DataTableDataProbeTests,LabRequestScopedGridTests}.cs)
    ;;
  datatable-definitions-execution)
    config=tests/mutation/stryker-datatable-definitions-execution.json
    test_classes=(Arquitectura.Tests.Modules.DataTableDefinitionTests Arquitectura.Tests.Modules.GridAggregatePlanTests Arquitectura.Tests.Modules.DataTableExposureTests Arquitectura.Tests.Modules.DataTableBaselineProbesTests Arquitectura.Tests.Modules.DataTableGridDataTests Arquitectura.Tests.Modules.LabRequestScopedGridTests)
    scope_files=(Modules/DataTable/Modules.DataTable/Contracts/DataTableOperators.cs
      Modules/DataTable/Modules.DataTable/Providers/GridAggregatePlan.cs
      Modules/DataTable/Modules.DataTable/Providers/GridDataProviderRegistry.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableDefinitionHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableGridDataHandlers.cs
      Modules/DataTable/Modules.DataTable/Modules.DataTable.csproj
      Arquitectura.Tests/Modules/{DataTableDefinitionTests,GridAggregatePlanTests,DataTableExposureTests,DataTableBaselineProbesTests,DataTableGridDataTests,LabRequestScopedGridTests}.cs)
    ;;
  datatable-preferences-views)
    config=tests/mutation/stryker-datatable-preferences-views.json
    test_classes=(Arquitectura.Tests.Modules.DataTablePreferencesTests Arquitectura.Tests.Modules.DataTableViewsTests Arquitectura.Tests.Modules.LabRequestScopedGridTests)
    scope_files=(Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTablePreferencesRules.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableViewRules.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTablePreferencesHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableViewsHandlers.cs
      Modules/DataTable/Modules.DataTable/Modules.DataTable.csproj
      Arquitectura.Tests/Modules/{DataTablePreferencesTests,DataTableViewsTests,LabRequestScopedGridTests}.cs
      Arquitectura.Tests/Persistence/RepositoryFailureClassificationTests.cs)
    ;;
  datatable-export-contract)
    config=tests/mutation/stryker-datatable-export-contract.json
    test_classes=(Arquitectura.Tests.Modules.DataTableExportContractTests Arquitectura.Tests.Modules.LabRequestScopedExportContractTests Arquitectura.Tests.Modules.DataTableExportPayloadTests Arquitectura.Tests.Modules.GridAccessPolicyTests Arquitectura.Tests.Modules.DataTableExposureTests Arquitectura.Tests.Mediator.ContractValidationGoldenTests Arquitectura.Tests.Modules.LabRequestScopedExportMalformedProjectionTests Arquitectura.Tests.Modules.ExportExpiryClockTests)
    scope_files=(Modules/DataTable/Modules.DataTable/Contracts/DataTableDtos.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableExportShapeRules.cs
      Modules/DataTable/Modules.DataTable/Persistence/ExportFilterPayload.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableExportStatusHandlers.cs
      Modules/DataTable/Modules.DataTable/Modules.DataTable.csproj
      Arquitectura.Tests/Modules/{DataTableExportContractTests,LabRequestScopedExportContractTests,DataTableExportPayloadTests,GridAccessPolicyTests,DataTableExposureTests,DataTableExportTests,LabRequestScopedExportTests,VerifierNestedFilterProbes,GridDataTestDoubles,LabRequestScopedExportMalformedProjectionTests,ExportExpiryClockTests}.cs
      Arquitectura.Tests/Mediator/ContractValidationGoldenTests.cs
      Arquitectura.Tests/Persistence/RepositoryFailureClassificationTests.cs)
    ;;
  datatable-validators)
    config=tests/mutation/stryker-datatable-validators.json
    test_classes=(Arquitectura.Tests.Modules.DataTableDefinitionTests Arquitectura.Tests.Modules.DataTableDataProbeTests Arquitectura.Tests.Modules.DataTablePreferencesTests Arquitectura.Tests.Modules.DataTableViewsTests Arquitectura.Tests.Modules.DataTableExportContractTests Arquitectura.Tests.Mediator.ContractValidationGoldenTests Arquitectura.Tests.Modules.DataTableValidatorBoundaryTests)
    scope_files=(Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableValidators.cs
      Modules/DataTable/Modules.DataTable/Modules.DataTable.csproj
      Arquitectura.Tests/Modules/{DataTableDefinitionTests,DataTableDataProbeTests,DataTablePreferencesTests,DataTableViewsTests,DataTableExportContractTests,DataTableValidatorBoundaryTests,DataTableExportTests,GridDataTestDoubles}.cs
      Arquitectura.Tests/Mediator/ContractValidationGoldenTests.cs
      Arquitectura.Tests/Persistence/RepositoryFailureClassificationTests.cs)
    ;;
  datatable-scoped-query-service)
    config=tests/mutation/stryker-datatable-scoped-query-service.json
    test_classes=(Arquitectura.Tests.Modules.LabRequestScopedGridTests Arquitectura.Tests.Modules.LabRequestScopedExportContractTests)
    scope_files=(Modules/DataTable/Modules.DataTable/Scoped/{LabRequestGridQueryRules,LabRequestGridService}.cs
      Modules/DataTable/Modules.DataTable/Modules.DataTable.csproj
      Arquitectura.Tests/Modules/{LabRequestScopedGridTests,LabRequestScopedExportContractTests,LabRequestScopedExportTests}.cs)
    ;;
  query-caching)
    config=tests/mutation/stryker-query-caching.json
    test_classes=(Arquitectura.Tests.Caching.QueryCachingExtensionsTests Arquitectura.Tests.Modules.WeatherForecastHandlerTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Abstractions/Caching/QueryCachingExtensions.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Caching/IDistributedCacheService.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Mediator/PipelineMarkers.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Modules/Weather/Modules.Weather/Contracts/WeatherQueries.cs
      Modules/Weather/Modules.Weather/Features/Weather/Handlers/WeatherForecastHandlers.cs
      Modules/Weather/Modules.Weather/Modules.Weather.csproj
      Arquitectura.Tests/Caching/QueryCachingExtensionsTests.cs Arquitectura.Tests/Modules/WeatherForecastHandlerTests.cs)
    ;;
  documents-service)
    config=tests/mutation/stryker-documents-service.json
    test_classes=(Arquitectura.Tests.Documents.DocumentServiceTests)
    scope_files=(Modules/Documents/Modules.Documents/Features/DocumentService.cs
      Modules/Documents/Modules.Documents/Modules.Documents.csproj
      Modules/Documents/Modules.Documents/{Contracts/DocumentContracts,Errors/DocumentErrors,Persistence/IDocumentRepository}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Documents/{IPrivateDocumentFileStore,IAuthorizedDocumentReader}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/{CommonErrors,DocumentFileErrors}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Identity/{ICurrentUser,IOrganizationPermissionAccess}.cs
      Arquitectura.Tests/Documents/DocumentServiceTests.cs)
    ;;
  pdf-report-jobs)
    config=tests/mutation/stryker-pdf-report-jobs.json
    test_classes=(Arquitectura.Tests.Documents.PdfReportJobServiceTests)
    scope_files=(Modules/Documents/Modules.Documents/Features/PdfReportJobService.cs
      Modules/Documents/Modules.Documents/Errors/PdfReportJobErrors.cs
      Modules/Documents/Modules.Documents/Contracts/PdfReportJobContracts.cs
      Modules/Documents/Modules.Documents/Persistence/IPdfReportJobRepository.cs
      Modules/Documents/Modules.Documents/Modules.Documents.csproj
      Modules/Documents/Modules.Documents.Api/Modules.Documents.Api.csproj
      Modules/Documents/Modules.Documents.Infrastructure/Modules.Documents.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Identity/{ICurrentUser,IOrganizationPermissionAccess}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/CommonErrors.cs
      Arquitectura.Tests/Documents/PdfReportJobServiceTests.cs)
    ;;
  sql-error-classification)
    config=tests/mutation/stryker-sql-error-classification.json
    test_classes=(Arquitectura.Tests.Persistence.SqlErrorClassificationTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/SqlErrorClassification.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/CommonErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.AspNetCore/ResultStatus.cs
      BuildingBlocks/BuildingBlocks.AspNetCore/BuildingBlocks.AspNetCore.csproj
      Arquitectura.Tests/Persistence/SqlErrorClassificationTests.cs)
    ;;
  abstractions-domain)
    config=tests/mutation/stryker-abstractions-domain.json
    test_classes=(Arquitectura.Tests.Domain.EntityTests Arquitectura.Tests.Domain.AuditableEntityTests
      Arquitectura.Tests.Domain.SpecificationTests Arquitectura.Tests.Domain.PaginatedResultTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Abstractions/Domain/Entity.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Specifications/Specification.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Pagination/Pagination.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Domain/{EntityTests,SpecificationTests}.cs)
    ;;
  organization-inbox)
    config=tests/mutation/stryker-organization-inbox.json
    test_classes=(Arquitectura.Tests.Modules.OrganizationInboxTests)
    scope_files=(Modules/Notifications/Modules.Notifications/Features/OrganizationInbox.cs
      Modules/Notifications/Modules.Notifications/Features/OrganizationNotificationSubscriptionAccess.cs
      Modules/Notifications/Modules.Notifications/Features/OrganizationInboxHandlers.cs
      Modules/Notifications/Modules.Notifications/Contracts/NotificationScopeId.cs
      Modules/Notifications/Modules.Notifications/Modules.Notifications.csproj
      Modules/Notifications/Modules.Notifications/Contracts/NotificationContracts.cs
      Modules/Notifications/Modules.Notifications/Contracts/INotificationWakePublisher.cs
      Modules/Notifications/Modules.Notifications/Contracts/IOrganizationNotificationSubscriptionAccess.cs
      Modules/Notifications/Modules.Notifications/Errors/OrganizationNotificationErrors.cs
      Modules/Notifications/Modules.Notifications/Persistence/IOrganizationNotificationRepository.cs
      Modules/Notifications/Modules.Notifications.Infrastructure/Jobs/LabNotificationOutboxConsumer.cs
      Modules/Notifications/Modules.Notifications.Infrastructure/Modules.Notifications.Infrastructure.csproj
      Arquitectura.Tests/Modules/OrganizationInboxTests.cs)
    ;;
  cache-invalidation)
    config=tests/mutation/stryker-cache-invalidation.json
    test_classes=(Arquitectura.Tests.Caching.CacheInvalidationBehaviorTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/Behaviors/CacheInvalidationBehavior.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Caching/IDistributedCacheService.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Mediator/{PipelineMarkers,IPipelineBehavior,IRequest,RequestError}.cs
      Arquitectura.Tests/Caching/CacheInvalidationBehaviorTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json)
    ;;
  mediator-resilience)
    config=tests/mutation/stryker-mediator-resilience.json
    test_classes=(Arquitectura.Tests.Mediator.ResilienceBehaviorTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/Behaviors/{MediatorResiliencePolicy,ResilienceBehavior}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/DependencyInjection/MediatorResilienceServiceCollectionExtensions.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/SqlErrorClassification.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/CommonErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Mediator/{PipelineMarkers,IPipelineBehavior,IRequest,RequestError}.cs
      Arquitectura.Tests/Mediator/ResilienceBehaviorTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json)
    ;;
  host-security-boundaries)
    config=tests/mutation/stryker-host-security-boundaries.json
    test_classes=(Arquitectura.Tests.Host.ApiKeyMiddlewareEdgeCaseTests Arquitectura.Tests.Host.ApiKeyMiddlewareTests
      Arquitectura.Tests.Host.CurrentUserTests Arquitectura.Tests.Host.ProductionDeploymentSettingsTests
      Arquitectura.Tests.Host.JobsApiAuthorizationFilterTests Arquitectura.Tests.Host.LogBodyRedactorTests
      Arquitectura.Tests.Host.RequestResponseLoggingMiddlewareTests)
    scope_files=(Arquitectura.Host/Identity/CurrentUser.cs Arquitectura.Host/Configuration/ProductionDeploymentSettings.cs
      Arquitectura.Host/Web/Middleware/{ApiKeyMiddleware,LogBodyRedactor,RequestResponseLoggingMiddleware}.cs
      Arquitectura.Host/Web/Jobs/{JobsApiAuthorizationFilter,JobsErrors}.cs
      Arquitectura.Host/Arquitectura.Host.csproj BuildingBlocks/BuildingBlocks.Abstractions/Identity/ICurrentUser.cs
      Arquitectura.Tests/Host/{ApiKeyMiddlewareEdgeCaseTests,ApiKeyMiddlewareTests,CurrentUserTests,ProductionDeploymentSettingsTests,JobsApiTests,LogBodyRedactorTests,RequestResponseLoggingMiddlewareTests}.cs)
    ;;
  auth-infrastructure-issuance)
    config=tests/mutation/stryker-auth-infrastructure-issuance.json
    test_classes=(Arquitectura.Tests.Modules.AuthClockTests Arquitectura.Tests.Modules.AccountRecoveryOptionsTests)
    scope_files=(Modules/Auth/Modules.Auth.Infrastructure/Auth/{JwtTokenService,JwtOptions,AccountRecoveryOptions,AccountRecoveryWorker}.cs
      Modules/Auth/Modules.Auth.Infrastructure/DependencyInjection/AuthModuleExtensions.cs
      Modules/Auth/Modules.Auth.Infrastructure/Persistence/UserRepository.cs
      Modules/Auth/Modules.Auth.Infrastructure/Modules.Auth.Infrastructure.csproj
      Modules/Auth/Modules.Auth/Modules.Auth.csproj
      Modules/Auth/Modules.Auth/Services/{IJwtTokenService,RefreshTokenHash,AccountRecovery}.cs
      Modules/Auth/Modules.Auth/Features/Auth/Handlers/AuthHandlers.cs
      Modules/Auth/Modules.Auth/Features/Auth/Validators/{AuthValidators,OwnSessionValidators,AccountRecoveryValidators}.cs
      Modules/Auth/Modules.Auth/Features/Auth/PasswordHasher.cs Modules/Auth/Modules.Auth/Domain/User.cs
      Modules/Auth/Modules.Auth/Errors/AuthErrors.cs Modules/Auth/Modules.Auth/Persistence/IUserRepository.cs
      Modules/Auth/Modules.Auth/Contracts/{AuthCommands,AuthDtos,SessionManagementContracts,AccountRecoveryContracts}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/DependencyInjection/ContractValidationServiceCollectionExtensions.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Modules/{AuthClockTests,AccountRecoveryOptionsTests}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  datatable-access-policy)
    config=tests/mutation/stryker-datatable-access-policy.json
    test_classes=(Arquitectura.Tests.Modules.GridAccessPolicyTests Arquitectura.Tests.Modules.LabRequestScopedGridTests)
    scope_files=(Modules/DataTable/Modules.DataTable/Providers/GridAccessPolicy.cs
      Modules/DataTable/Modules.DataTable/Scoped/{LabRequestGridAccess,LabRequestGridErrors,ILabRequestGridRepository}.cs
      Modules/DataTable/Modules.DataTable/Contracts/DataTableRequests.cs
      Modules/DataTable/Modules.DataTable/Providers/GridDataProviderRegistry.cs
      Modules/DataTable/Modules.DataTable/Scoped/{LabRequestGridQueryRules,LabRequestGridService}.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/{DataTableDefinitionHandlers,DataTableGridDataHandlers,DataTableHandlers,DataTableExportStatusHandlers,DataTablePreferencesHandlers,DataTableViewsHandlers}.cs
      Modules/DataTable/Modules.DataTable/Modules.DataTable.csproj
      Modules/DataTable/Modules.DataTable.Infrastructure/Persistence/Scoped/LabRequestGridDataProvider.cs
      Modules/DataTable/Modules.DataTable.Infrastructure/Modules.DataTable.Infrastructure.csproj
      Arquitectura.Tests/Modules/{GridAccessPolicyTests,LabRequestScopedGridTests,GridDataTestDoubles}.cs
      .editorconfig Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json)
    ;;
  jobs-adapters-registration)
    config=tests/mutation/stryker-jobs-adapters-registration.json
    test_classes=(Arquitectura.Tests.Jobs.JobsAbstractionTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/Jobs/{BackgroundJobFilterProvider,HangfireBackgroundJobQueue,HangfireRecurringJobScheduler,JobServiceCollectionExtensions,UnavailableBackgroundJobQueue,UnavailableRecurringJobScheduler}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Jobs/{BackgroundJobRetryAttribute,DisableConcurrentJobExecutionAttribute,IBackgroundJobQueue,IRecurringJobScheduler}.cs
      Modules/Weather/Modules.Weather.Infrastructure/Modules.Weather.Infrastructure.csproj
      Modules/Weather/Modules.Weather.Infrastructure/Jobs/WeatherForecastJobs.cs
      Arquitectura.Tests/Jobs/JobsAbstractionTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json)
    ;;
  notification-transport-security)
    config=tests/mutation/stryker-notification-transport-security.json
    test_classes=(Arquitectura.Tests.Host.OrganizationNotificationTransportTests)
    scope_files=(Modules/Notifications/Modules.Notifications.Api/{OrganizationNotificationsHub,HubNotificationWakePublisher}.cs
      Modules/Notifications/Modules.Notifications.Api/Modules.Notifications.Api.csproj
      Modules/Notifications/Modules.Notifications/Modules.Notifications.csproj
      Modules/Notifications/Modules.Notifications/Contracts/{NotificationScopeId,INotificationWakePublisher,IOrganizationNotificationSubscriptionAccess,NotificationContracts}.cs
      Modules/Notifications/Modules.Notifications/Errors/OrganizationNotificationErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.AspNetCore/BuildingBlocks.AspNetCore.csproj
      Arquitectura.Tests/Host/OrganizationNotificationTransportTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json)
    ;;
  email-notification-rendering)
    config=tests/mutation/stryker-email-notification-rendering.json
    test_classes=(Arquitectura.Tests.Notifications.FailureAlertDeduplicatorTests Arquitectura.Tests.Notifications.EmailTemplateRendererTests
      Arquitectura.Tests.Notifications.EmailNotificationOptionsTests Arquitectura.Tests.Notifications.JobLifecycleEmailTests
      Arquitectura.Tests.Notifications.RedisFailureAlertDeduplicatorTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/Notifications/{EmailTemplateRenderer,EmailNotificationOptions,FailureAlertDeduplicator,FailureAlertEmail,JobLifecycleEmail}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Notifications/Templates/{failure-alert,job-lifecycle}.{html,txt}
      BuildingBlocks/BuildingBlocks.Abstractions/Notifications/FailureAlert.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Notifications/NotificationsTests.cs Arquitectura.Tests/Persistence/RepositoryFailureClassificationTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  lab-custom-field-boundaries)
    config=tests/mutation/stryker-lab-custom-field-boundaries.json
    test_classes=(Arquitectura.Tests.Modules.LabCustomFieldRulesTests Arquitectura.Tests.Modules.LabCustomFieldServiceTests)
    scope_files=(Modules/LabRequests/Modules.LabRequests/Features/{LabCustomFieldHandlers,LabCustomFieldValidators,LabCustomFieldRules,LabRequestService}.cs
      Modules/LabRequests/Modules.LabRequests/Contracts/{LabCustomFieldContracts,LabRequestContracts}.cs
      Modules/LabRequests/Modules.LabRequests/Errors/{LabCustomFieldErrors,LabRequestErrors}.cs
      Modules/LabRequests/Modules.LabRequests/Persistence/ILabRequestRepository.cs
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Identity/ICurrentUser.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Mediator/ResultRequestExtensions.cs
      Arquitectura.Tests/Modules/{LabCustomFieldRulesTests,LabCustomFieldServiceTests}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  organization-repository-contracts)
    config=tests/mutation/stryker-organization-repository-contracts.json
    test_classes=(Arquitectura.Tests.Persistence.OrganizationRbacRepositoryContractTests Arquitectura.Tests.Persistence.OrganizationRbacRepositoryFailureTests
      Arquitectura.Tests.Persistence.OrganizationRepositoryFailureTests Arquitectura.Tests.Persistence.RepositoryResponseResultTests)
    scope_files=(Modules/Organizations/Modules.Organizations.Infrastructure/Persistence/{OrganizationRbacRepository,OrganizationRepository,DocumentSeriesRepository,OrganizationSettingsRepository,WorkContextRepository}.cs
      Modules/Organizations/Modules.Organizations.Infrastructure/Modules.Organizations.Infrastructure.csproj
      Modules/Organizations/Modules.Organizations/Modules.Organizations.csproj
      Modules/Organizations/Modules.Organizations/Persistence/{IOrganizationRbacRepository,IOrganizationRepository,IOrganizationInvitationRepository,IDocumentSeriesRepository,IOrganizationSettingsRepository,IWorkContextRepository}.cs
      Modules/Organizations/Modules.Organizations/Contracts/{OrganizationRbacContracts,OrganizationInvitationContracts,OrganizationQueries,DocumentSeriesContracts,OrganizationSettingsContracts,WorkContextContracts}.cs
      Modules/Organizations/Modules.Organizations/Errors/{OrganizationErrors,DocumentSeriesErrors,OrganizationSettingsErrors}.cs
      Modules/Notifications/Modules.Notifications.Infrastructure/Persistence/OrganizationNotificationRepository.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Persistence/IDbConnectionFactory.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/SqlErrorClassification.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Persistence/{OrganizationRbacRepositoryContractTests,OrganizationRbacRepositoryFailureTests,OrganizationRepositoryFailureTests,RepositoryResponseResultTests,LabRequestSqlFixture,RepositoryFailureClassificationTests}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  infra-cache-persistence)
    config=tests/mutation/stryker-infra-cache-persistence.json
    test_classes=(Arquitectura.Tests.Caching.RedisCacheServiceTests Arquitectura.Tests.Caching.RedisCacheFailureBoundaryTests
      Arquitectura.Tests.Persistence.UnitOfWorkBoundaryTests Arquitectura.Tests.Persistence.DbConnectionFactoryTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/Caching/RedisCacheService.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/{UnitOfWork,DbConnectionFactory}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Caching/IDistributedCacheService.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Persistence/IDbConnectionFactory.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Caching/{RedisCacheServiceTests,RedisCacheFailureBoundaryTests}.cs
      Arquitectura.Tests/Persistence/{UnitOfWorkBoundaryTests,DbConnectionFactoryTests,RepositoryFailureClassificationTests,LabRequestSqlFixture}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  infra-health-checks)
    config=tests/mutation/stryker-infra-health-checks.json
    test_classes=(Arquitectura.Tests.Persistence.InfrastructureHealthCheckTests Arquitectura.Tests.Persistence.SqlHealthCheckBoundaryTests Arquitectura.Tests.Persistence.SqlHealthCheckCancellationProbe)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/HealthChecks/InfrastructureHealthChecks.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Persistence/IDbConnectionFactory.cs
      Arquitectura.Tests/Persistence/{InfrastructureHealthCheckTests,SqlHealthCheckBoundaryTests,SqlHealthCheckCancellationProbe}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json
      tests/TestcontainersPilot/packages.lock.json .editorconfig)
    ;;
  datatable-sql-provider-contracts)
    config=tests/mutation/stryker-datatable-sql-provider-contracts.json
    test_classes=(Arquitectura.Tests.Modules.DataTableGridDataTests Arquitectura.Tests.Persistence.LabRequestGridRepositoryTests)
    scope_files=(Modules/DataTable/Modules.DataTable.Infrastructure/Persistence/Providers/{GridQueryPayload,WeatherForecastGridDataProvider}.cs
      Modules/DataTable/Modules.DataTable.Infrastructure/Persistence/Scoped/{LabRequestGridDataProvider,LabRequestGridRepository}.cs
      Modules/DataTable/Modules.DataTable.Infrastructure/Modules.DataTable.Infrastructure.csproj
      Modules/DataTable/Modules.DataTable/Modules.DataTable.csproj
      Modules/DataTable/Modules.DataTable/Contracts/{DataTableDefinitionDtos,DataTableDtos,DataTableLimits,DataTableOperators,DataTablePreferencesDtos,DataTableQueryDtos,DataTableRequests,DataTableViewDtos,GroupByJsonConverter}.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/{DataTableQueryRules,DataTableValidators,DataTableGroupByRules}.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableGridDataHandlers.cs
      Modules/DataTable/Modules.DataTable/Scoped/{LabRequestGridAccess,LabRequestGridErrors,LabRequestGridQueryRules,ILabRequestGridRepository}.cs
      Modules/DataTable/Modules.DataTable/Providers/{GridAccessPolicy,GridAggregatePlan}.cs
      Modules/DataTable/Modules.DataTable/Errors/DataTableErrors.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/SqlErrorClassification.cs
      Arquitectura.Tests/Modules/DataTableGridDataTests.cs
      Arquitectura.Tests/Persistence/{LabRequestGridRepositoryTests,RepositoryFailureClassificationTests}.cs
      .editorconfig Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json)
    ;;
  import-stream-guard)
    config=tests/mutation/stryker-import-stream-guard.json
    test_classes=(Arquitectura.Tests.Importing.ImportFileReaderTests Arquitectura.Tests.Importing.ImportPackageBoundaryTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/Importing/{ImportFileReader,ImportInputStream,ImportReadLimits,XlsxPackageGuard}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/ImportErrors.cs
      Arquitectura.Tests/Importing/{ImportFileReaderTests,ImportPackageBoundaryTests}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  documents-durability)
    config=tests/mutation/stryker-documents-durability.json
    test_classes=(Arquitectura.Tests.Documents.DocumentRecoveryTests Arquitectura.Tests.Documents.PdfReportDispatchTests Arquitectura.Tests.Documents.DocumentRepositoryFailureTests Arquitectura.Tests.Documents.PdfReportJobRepositoryContractTests Arquitectura.Tests.Documents.PdfReportJobRepositoryFailureTests)
    scope_files=(Modules/Documents/Modules.Documents.Infrastructure/Jobs/{DocumentRecoveryService,PdfReportDispatchService}.cs
      Modules/Documents/Modules.Documents.Infrastructure/Persistence/{DocumentRepository,PdfReportJobRepository}.cs
      Modules/Documents/Modules.Documents.Infrastructure/Modules.Documents.Infrastructure.csproj
      Modules/Documents/Modules.Documents/Modules.Documents.csproj
      Modules/Documents/Modules.Documents/Persistence/{IDocumentRepository,IPdfReportJobRepository}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Documents/IPrivateDocumentFileStore.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Persistence/IDbConnectionFactory.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Jobs/IBackgroundJobQueue.cs
      Arquitectura.Tests/Documents/{DocumentRecoveryTests,PdfReportDispatchTests,DocumentRepositoryFailureTests,PdfReportJobRepositoryContractTests,PdfReportJobRepositoryFailureTests}.cs
      Arquitectura.Tests/Fixtures/ObservedTimerTimeProvider.cs
      Arquitectura.Tests/Documents/{DocumentSqlFixture,DocumentDurabilityLogger}.cs
      Arquitectura.Tests/Persistence/RepositoryFailureClassificationTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json
      tests/TestcontainersPilot/packages.lock.json .editorconfig)
    ;;
  lab-request-workflow-persistence)
    config=tests/mutation/stryker-lab-request-workflow-persistence.json
    test_classes=(Arquitectura.Tests.Persistence.LabRequestSubmissionRepositoryTests Arquitectura.Tests.Persistence.LabRequestSubmissionTransactionContractTests
      Arquitectura.Tests.Persistence.LabRequestTransitionRepositoryTests Arquitectura.Tests.Persistence.LabRequestOutboxRepositoryTests)
    scope_files=(Modules/LabRequests/Modules.LabRequests.Infrastructure/Persistence/{LabRequestSubmissionRepository,LabRequestTransitionRepository,LabRequestCorrelation,LabRequestOutboxRepository}.cs
      Modules/LabRequests/Modules.LabRequests.Infrastructure/Modules.LabRequests.Infrastructure.csproj
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      Modules/LabRequests/Modules.LabRequests/Contracts/{LabRequestContracts,LabRequestSubmitContracts,LabRequestTransitionContracts}.cs
      Modules/LabRequests/Modules.LabRequests/Features/{LabRequestSubmission,LabRequestTransition}.cs
      Modules/LabRequests/Modules.LabRequests/Errors/{LabRequestErrors,LabRequestOutboxErrors}.cs
      Modules/LabRequests/Modules.LabRequests/Persistence/{ILabRequestSubmissionRepository,ILabRequestTransitionRepository,ILabRequestOutboxRepository}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Jobs/DurableJobTrace.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/SqlErrorClassification.cs
      Arquitectura.Tests/Persistence/{LabRequestSubmissionRepositoryTests,LabRequestTransitionRepositoryTests,LabRequestOutboxRepositoryTests,LabRequestSqlFixture,RepositoryFailureClassificationTests}.cs
      .editorconfig Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json)
    ;;
  host-jobs-state-boundaries)
    config=tests/mutation/stryker-host-jobs-state-boundaries.json
    test_classes=(Arquitectura.Tests.Host.HangfireJobsStoreTests Arquitectura.Tests.Host.HangfireJobsServiceTests Arquitectura.Tests.Host.JobsStateBoundaryTests)
    scope_files=(Arquitectura.Host/Web/Jobs/{HangfireJobsService,HangfireJobsStore,JobQueryRules,JobsApiDtos,JobsErrors,IHangfireJobsService,IHangfireJobsStore}.cs
      Arquitectura.Host/Arquitectura.Host.csproj BuildingBlocks/BuildingBlocks.Abstractions/Errors/CommonErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Mediator/RequestError.cs
      Arquitectura.Tests/Host/{JobsApiTests,JobsStateBoundaryTests}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  labrequest-projection-contracts)
    config=tests/mutation/stryker-labrequest-projection-contracts.json
    test_classes=(Arquitectura.Tests.Persistence.LabRequestRepositoryContractTests Arquitectura.Tests.Persistence.LabRequestRepositoryFailureTests Arquitectura.Tests.Persistence.LabRequestHistoryRepositoryTests Arquitectura.Tests.Persistence.LabRequestAuditRepositoryTests Arquitectura.Tests.Persistence.LabCustomFieldRepositoryTests Arquitectura.Tests.Persistence.LabRequestTraceRepositoryTests Arquitectura.Tests.Documents.PdfReportSourceReaderTests)
    scope_files=(Modules/LabRequests/Modules.LabRequests.Infrastructure/Persistence/{LabRequestRepository,LabRequestTraceRepository,LabRequestReportReader,LabRequestCorrelation}.cs
      Modules/LabRequests/Modules.LabRequests.Infrastructure/Modules.LabRequests.Infrastructure.csproj
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      Modules/LabRequests/Modules.LabRequests/Persistence/{ILabRequestRepository,ILabRequestTraceRepository}.cs
      Modules/LabRequests/Modules.LabRequests/Contracts/{LabRequestContracts,LabRequestAuditContracts,LabRequestTransitionContracts,LabRequestTraceContracts,LabCustomFieldContracts}.cs
      Modules/LabRequests/Modules.LabRequests/Features/{LabRequestValidators,LabRequestTransition,LabRequestPricingRules,LabCustomFieldRules,LabRequestAuditHandlers,LabRequestTrace}.cs
      Modules/LabRequests/Modules.LabRequests/Errors/{LabRequestErrors,LabCustomFieldErrors}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Requests/IAuthorizedLabRequestReportReader.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Documents/{IDocumentTraceScope,IPrivateDocumentFileStore}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Persistence/IDbConnectionFactory.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/SqlErrorClassification.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Jobs/DurableJobTrace.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Modules/Documents/Modules.Documents.Infrastructure/Persistence/DocumentTraceScope.cs
      Arquitectura.Tests/Persistence/{LabRequestRepositoryContractTests,LabRequestRepositoryFailureTests,LabRequestHistoryRepositoryTests,LabRequestAuditRepositoryTests,LabCustomFieldRepositoryTests,LabRequestTraceRepositoryTests,LabRequestSqlFixture,RepositoryFailureClassificationTests}.cs
      Arquitectura.Tests/Documents/PdfReportSourceReaderTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  datatable-export-composition-repository)
    config=tests/mutation/stryker-datatable-export-composition-repository.json
    test_classes=(Arquitectura.Tests.Modules.DataTableBaselineProbesTests Arquitectura.Tests.Persistence.LabRequestGridRepositoryTests Arquitectura.Tests.Modules.DataTableExportInfrastructureContractTests)
    scope_files=(Modules/DataTable/Modules.DataTable.Infrastructure/Persistence/DataTableRepository.cs
      Modules/DataTable/Modules.DataTable.Infrastructure/Jobs/{BackgroundJobExportJobQueue,DataTableExportOptions,DataTableExportJob,ExportRecoveryService}.cs
      Modules/DataTable/Modules.DataTable.Infrastructure/DependencyInjection/DataTableModuleExtensions.cs
      Modules/DataTable/Modules.DataTable.Infrastructure/Modules.DataTable.Infrastructure.csproj
      Modules/DataTable/Modules.DataTable/Modules.DataTable.csproj
      Modules/DataTable/Modules.DataTable/Contracts/{DataTableDefinitionDtos,DataTableDtos,DataTableLimits,DataTableOperators,DataTablePreferencesDtos,DataTableQueryDtos,DataTableRequests,DataTableViewDtos,GroupByJsonConverter}.cs
      Modules/DataTable/Modules.DataTable/Persistence/{IDataTableRepository,ExportModels,ExportFilterPayload,IExportFileStorage}.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableValidators.cs
      Modules/DataTable/Modules.DataTable/Errors/DataTableErrors.cs
      Modules/DataTable/Modules.DataTable/Providers/{GridDataProviderRegistry,GridAccessPolicy,IGridDataProvider,IGridDataProviderRegistry}.cs
      Modules/DataTable/Modules.DataTable.Infrastructure/Persistence/Scoped/{LabRequestGridRepository,LabRequestGridDataProvider}.cs
      Modules/DataTable/Modules.DataTable.Infrastructure/Persistence/Providers/WeatherForecastGridDataProvider.cs
      Modules/DataTable/Modules.DataTable.Infrastructure/Persistence/ExportFileStorage.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/SqlErrorClassification.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Jobs/DurableJobTrace.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Jobs/IBackgroundJobQueue.cs
      Arquitectura.Tests/Persistence/{LabRequestGridRepositoryTests,RepositoryFailureClassificationTests}.cs
      Arquitectura.Tests/Modules/{DataTableBaselineProbesTests,DataTableExportInfrastructureContractTests,DataTableExportTests,DataTableInfrastructureFailureTests,GridDataTestDoubles}.cs
      .editorconfig Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json)
    ;;
  labrequest-import-reader)
    config=tests/mutation/stryker-labrequest-import-reader.json
    test_classes=(Arquitectura.Tests.Modules.LabRequestImportTests)
    scope_files=(Modules/LabRequests/Modules.LabRequests.Infrastructure/Importing/{LabRequestImportReader,LabRequestImportRepository}.cs
      Modules/LabRequests/Modules.LabRequests.Infrastructure/Modules.LabRequests.Infrastructure.csproj
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      Modules/LabRequests/Modules.LabRequests/Importing/{LabRequestImportContracts,LabRequestImportErrors,LabRequestImportHandlers,LabRequestImportService}.cs
      Modules/LabRequests/Modules.LabRequests/Contracts/LabRequestImportContracts.cs
      Modules/LabRequests/Modules.LabRequests/Features/LabRequestValidators.cs
      Modules/LabRequests/Modules.LabRequests/Errors/LabRequestErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Documents/IAuthorizedDocumentReader.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Identity/{IOrganizationPermissionAccess,ICurrentUser}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/{CommonErrors,ImportErrors}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Persistence/IDbConnectionFactory.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Importing/{ImportFileReader,ImportInputStream,ImportReadLimits,XlsxPackageGuard}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/SqlErrorClassification.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Jobs/DurableJobTrace.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Persistence/{LabRequestImportRepositoryTests,LabRequestSqlFixture,RepositoryFailureClassificationTests}.cs
      Arquitectura.Tests/Modules/LabRequestImportTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  labrequest-import-repository)
    config=tests/mutation/stryker-labrequest-import-repository.json
    test_classes=(Arquitectura.Tests.Persistence.LabRequestImportRepositoryTests)
    scope_files=(Modules/LabRequests/Modules.LabRequests.Infrastructure/Importing/{LabRequestImportReader,LabRequestImportRepository}.cs
      Modules/LabRequests/Modules.LabRequests.Infrastructure/Modules.LabRequests.Infrastructure.csproj
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      Modules/LabRequests/Modules.LabRequests/Importing/{LabRequestImportContracts,LabRequestImportErrors,LabRequestImportHandlers,LabRequestImportService}.cs
      Modules/LabRequests/Modules.LabRequests/Contracts/LabRequestImportContracts.cs
      Modules/LabRequests/Modules.LabRequests/Features/LabRequestValidators.cs
      Modules/LabRequests/Modules.LabRequests/Errors/LabRequestErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Documents/IAuthorizedDocumentReader.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Identity/{IOrganizationPermissionAccess,ICurrentUser}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/{CommonErrors,ImportErrors}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Persistence/IDbConnectionFactory.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Importing/{ImportFileReader,ImportInputStream,ImportReadLimits,XlsxPackageGuard}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/SqlErrorClassification.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Jobs/DurableJobTrace.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Persistence/{LabRequestImportRepositoryTests,LabRequestSqlFixture,RepositoryFailureClassificationTests}.cs
      Arquitectura.Tests/Modules/LabRequestImportTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  host-http-defense-boundaries)
    config=tests/mutation/stryker-host-http-defense-boundaries.json
    test_classes=(Arquitectura.Tests.Host.GlobalExceptionHandlerTests Arquitectura.Tests.Host.HostHttpDefenseTests)
    scope_files=(Arquitectura.Host/Web/Middleware/{GlobalExceptionHandler,SecurityHeadersMiddleware,HangfireDashboardAuthorizationFilter}.cs
      Arquitectura.Host/Arquitectura.Host.csproj BuildingBlocks/BuildingBlocks.Abstractions/Notifications/FailureAlert.cs
      Arquitectura.Tests/Host/{GlobalExceptionHandlerTests,OrganizationTransportSecurityTests}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  infra-observability-safety)
    config=tests/mutation/stryker-infra-observability-safety.json
    test_classes=(Arquitectura.Tests.Modules.DurableJobTraceTests Arquitectura.Tests.Notifications.LoggingBehaviorAlertTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/Jobs/DurableJobTrace.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Behaviors/LoggingBehavior.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Mediator/{IRequest,IPipelineBehavior,RequestError}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Notifications/FailureAlert.cs
      Arquitectura.Tests/Modules/DurableJobTraceTests.cs
      Arquitectura.Tests/Notifications/NotificationsTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json
      tests/TestcontainersPilot/packages.lock.json .editorconfig)
    ;;
  notification-durable-consumer)
    config=tests/mutation/stryker-notification-durable-consumer.json
    test_classes=(Arquitectura.Tests.Modules.OrganizationInboxTests)
    scope_files=(Modules/Notifications/Modules.Notifications.Infrastructure/Jobs/LabNotificationOutboxConsumer.cs
      Modules/Notifications/Modules.Notifications.Infrastructure/Modules.Notifications.Infrastructure.csproj
      Modules/Notifications/Modules.Notifications/Modules.Notifications.csproj
      Modules/Notifications/Modules.Notifications/Contracts/{INotificationWakePublisher,IOrganizationNotificationSubscriptionAccess,NotificationContracts,NotificationScopeId}.cs
      Modules/Notifications/Modules.Notifications/Persistence/IOrganizationNotificationRepository.cs
      Modules/Notifications/Modules.Notifications/Features/{OrganizationInbox,OrganizationInboxHandlers,OrganizationNotificationSubscriptionAccess}.cs
      Modules/Notifications/Modules.Notifications/Errors/OrganizationNotificationErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Jobs/LabRequestOutboxEvent.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Identity/ICurrentUser.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Persistence/IDbConnectionFactory.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/SqlErrorClassification.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Persistence/{LabRequestSqlFixture,RepositoryFailureClassificationTests}.cs
      Arquitectura.Tests/Modules/OrganizationInboxTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  notification-repository-contract)
    config=tests/mutation/stryker-notification-repository-contract.json
    test_classes=(Arquitectura.Tests.Persistence.OrganizationNotificationRepositoryTests)
    scope_files=(Modules/Notifications/Modules.Notifications.Infrastructure/Persistence/OrganizationNotificationRepository.cs
      Modules/Notifications/Modules.Notifications.Infrastructure/Modules.Notifications.Infrastructure.csproj
      Modules/Notifications/Modules.Notifications/Modules.Notifications.csproj
      Modules/Notifications/Modules.Notifications/Contracts/{INotificationWakePublisher,IOrganizationNotificationSubscriptionAccess,NotificationContracts,NotificationScopeId}.cs
      Modules/Notifications/Modules.Notifications/Persistence/IOrganizationNotificationRepository.cs
      Modules/Notifications/Modules.Notifications/Features/{OrganizationInbox,OrganizationInboxHandlers,OrganizationNotificationSubscriptionAccess}.cs
      Modules/Notifications/Modules.Notifications/Errors/OrganizationNotificationErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Jobs/LabRequestOutboxEvent.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Identity/ICurrentUser.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Persistence/IDbConnectionFactory.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/SqlErrorClassification.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Persistence/{LabRequestSqlFixture,RepositoryFailureClassificationTests}.cs
      Arquitectura.Tests/Persistence/OrganizationNotificationRepositoryTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  auth-user-repository)
    config=tests/mutation/stryker-auth-user-repository.json
    test_classes=(Arquitectura.Tests.Persistence.AccountTokenRepositoryTests Arquitectura.Tests.Persistence.OwnSessionRepositoryTests Arquitectura.Tests.Persistence.PasswordChangeRepositoryTests Arquitectura.Tests.Persistence.RepositoryFailureClassificationTests Arquitectura.Tests.Persistence.AuthUserRepositoryContractTests)
    scope_files=(Modules/Auth/Modules.Auth.Infrastructure/Persistence/UserRepository.cs
      Modules/Auth/Modules.Auth.Infrastructure/Modules.Auth.Infrastructure.csproj
      Modules/Auth/Modules.Auth/Modules.Auth.csproj
      Modules/Auth/Modules.Auth/Domain/User.cs
      Modules/Auth/Modules.Auth/Persistence/IUserRepository.cs
      Modules/Auth/Modules.Auth/Contracts/{AccountRecoveryContracts,AuthDtos,SessionManagementContracts}.cs
      Modules/Auth/Modules.Auth/Services/{AccountRecovery,RefreshTokenHash}.cs
      Modules/Auth/Modules.Auth/Errors/AuthErrors.cs
      Modules/Weather/Modules.Weather.Infrastructure/Persistence/WeatherForecastRepository.cs
      Modules/DataTable/Modules.DataTable.Infrastructure/Persistence/DataTableRepository.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Persistence/IDbConnectionFactory.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/SqlErrorClassification.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Persistence/{AccountTokenRepositoryTests,OwnSessionRepositoryTests,PasswordChangeRepositoryTests,RepositoryFailureClassificationTests,AuthUserRepositoryContractTests}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  weather-repository-boundaries)
    config=tests/mutation/stryker-weather-repository-boundaries.json
    test_classes=(Arquitectura.Tests.Persistence.WeatherRepositoryContractTests)
    scope_files=(Modules/Weather/Modules.Weather.Infrastructure/Persistence/WeatherForecastRepository.cs
      Modules/Weather/Modules.Weather.Infrastructure/Modules.Weather.Infrastructure.csproj
      Modules/Weather/Modules.Weather/Modules.Weather.csproj
      Modules/Weather/Modules.Weather/{Contracts/WeatherDtos,Persistence/IWeatherForecastRepository,Errors/WeatherErrors}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Persistence/IDbConnectionFactory.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/SqlErrorClassification.cs
      Arquitectura.Tests/Persistence/{WeatherRepositoryContractTests,LabRequestSqlFixture,RepositoryFailureClassificationTests}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  pdf-renderer-boundaries)
    config=tests/mutation/stryker-pdf-renderer-boundaries.json
    test_classes=(Arquitectura.Tests.Documents.PdfReportRendererTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/Documents/{PdfReportRenderer,PdfReport}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/PdfReportErrors.cs
      Arquitectura.Tests/Documents/PdfReportRendererTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  organization-job-panel-repository)
    config=tests/mutation/stryker-organization-job-panel-repository.json
    test_classes=(Arquitectura.Tests.OrganizationJobs.OrganizationJobPanelRepositoryTests)
    scope_files=(Modules/Organizations/Modules.Organizations.Infrastructure/Persistence/OrganizationJobPanelRepository.cs
      Modules/Organizations/Modules.Organizations.Infrastructure/DependencyInjection/OrganizationJobPanelOptions.cs
      Modules/Organizations/Modules.Organizations.Infrastructure/Modules.Organizations.Infrastructure.csproj
      Modules/Organizations/Modules.Organizations/Modules.Organizations.csproj
      Modules/Organizations/Modules.Organizations/Persistence/IOrganizationJobPanelRepository.cs
      Modules/Organizations/Modules.Organizations/Contracts/OrganizationJobContracts.cs
      Modules/Organizations/Modules.Organizations/Errors/{OrganizationErrors,OrganizationJobErrors}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Jobs/IPdfReportJobScope.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/SqlErrorClassification.cs
      Arquitectura.Tests/OrganizationJobs/OrganizationJobPanelRepositoryTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json
      tests/TestcontainersPilot/packages.lock.json .editorconfig)
    ;;
  auth-account-recovery-worker)
    config=tests/mutation/stryker-auth-account-recovery-worker.json
    test_classes=(Arquitectura.Tests.Modules.AccountRecoveryWorkerTests)
    scope_files=(Modules/Auth/Modules.Auth.Infrastructure/Auth/AccountRecoveryWorker.cs
      Modules/Auth/Modules.Auth.Infrastructure/Auth/AccountRecoveryOptions.cs
      Modules/Auth/Modules.Auth.Infrastructure/Modules.Auth.Infrastructure.csproj
      Modules/Auth/Modules.Auth/Modules.Auth.csproj
      Modules/Auth/Modules.Auth/Persistence/IUserRepository.cs
      Modules/Auth/Modules.Auth/Services/{AccountRecovery,RefreshTokenHash}.cs
      Modules/Auth/Modules.Auth/Errors/AuthErrors.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Notifications/{IEmailSender,SmtpEmailSender,EmailNotificationOptions}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Modules/AccountRecoveryWorkerTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  lab-request-outbox-delivery)
    config=tests/mutation/stryker-lab-request-outbox-delivery.json
    test_classes=(Arquitectura.Tests.Modules.LabRequestOutboxWorkerTests)
    scope_files=(Modules/LabRequests/Modules.LabRequests.Infrastructure/Jobs/{LabRequestOutboxWorker,LabRequestLocalReceiptConsumer}.cs
      Modules/LabRequests/Modules.LabRequests.Infrastructure/DependencyInjection/LabRequestsModuleExtensions.cs
      Modules/LabRequests/Modules.LabRequests.Infrastructure/Modules.LabRequests.Infrastructure.csproj
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      Modules/LabRequests/Modules.LabRequests/Persistence/ILabRequestOutboxRepository.cs
      Modules/LabRequests/Modules.LabRequests/Errors/LabRequestOutboxErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Jobs/LabRequestOutboxEvent.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Jobs/DurableJobTrace.cs
      Arquitectura.Tests/Modules/LabRequestOutboxWorkerTests.cs
      Arquitectura.Tests/Persistence/RepositoryFailureClassificationTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json
      tests/TestcontainersPilot/packages.lock.json .editorconfig)
    ;;
  mediator-diagnostics-boundaries)
    config=tests/mutation/stryker-mediator-diagnostics-boundaries.json
    test_classes=(Arquitectura.Tests.Mediator.DiagnosticsBehaviorTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/Behaviors/{DiagnosticsBehavior,LoggingBehavior}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Mediator/{IRequest,IPipelineBehavior,RequestError}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/CommonErrors.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Notifications/NullFailureAlertQueue.cs
      Modules/DataTable/Modules.DataTable/Errors/DataTableErrors.cs
      Arquitectura.Tests/Mediator/DiagnosticsBehaviorTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  host-audit-boundaries)
    config=tests/mutation/stryker-host-audit-boundaries.json
    test_classes=(Arquitectura.Tests.Host.HostAuditBoundaryTests)
    scope_files=(Arquitectura.Host/Web/Middleware/{AuditTrailMiddleware,ApiKeyMiddleware}.cs
      Arquitectura.Host/Arquitectura.Host.csproj
      Arquitectura.Tests/Host/ProductionAuthenticationBoundaryTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  host-notification-jobs)
    config=tests/mutation/stryker-host-notification-jobs.json
    test_classes=(Arquitectura.Tests.Notifications.BackgroundJobFailureAlertQueueTests Arquitectura.Tests.Notifications.SendFailureAlertJobTests Arquitectura.Tests.Notifications.BackgroundJobJobLifecycleEventQueueTests Arquitectura.Tests.Notifications.SendJobLifecycleEventJobTests Arquitectura.Tests.Notifications.JobLifecycleNotificationFilterTests)
    scope_files=(Arquitectura.Host/Web/Notifications/{BackgroundJobFailureAlertQueue,BackgroundJobJobLifecycleEventQueue,SendFailureAlertJob,SendJobLifecycleEventJob,JobLifecycleNotificationFilter}.cs
      Arquitectura.Host/Arquitectura.Host.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Jobs/{IBackgroundJobQueue,BackgroundJobEventExcludedAttribute,BackgroundJobRetryAttribute}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Notifications/{FailureAlert,JobLifecycleEvent}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Notifications/{EmailNotificationOptions,FailureAlertDeduplicator,EmailTemplateRenderer,FailureAlertEmail,JobLifecycleEmail,IEmailSender}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Notifications/NotificationsTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  contract-validation-composition)
    config=tests/mutation/stryker-contract-validation-composition.json
    test_classes=(Arquitectura.Tests.Mediator.CompositeContractConsumerTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/DependencyInjection/ContractValidationServiceCollectionExtensions.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Mediator/{IRequest,RequestError}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/CommonErrors.cs
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      Modules/LabRequests/Modules.LabRequests/Features/LabRequestValidators.cs
      Modules/LabRequests/Modules.LabRequests/Contracts/LabRequestContracts.cs
      Arquitectura.Tests/Mediator/CompositeContractConsumerTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json
      tests/TestcontainersPilot/packages.lock.json .editorconfig)
    ;;
  mediator-sender-composition)
    config=tests/mutation/stryker-mediator-sender-composition.json
    test_classes=(Arquitectura.Tests.Mediator.SenderContractTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/Mediator/Sender.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/DependencyInjection/MediatorServiceCollectionExtensions.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Mediator/{IRequest,ISender,RequestError}.cs
      Arquitectura.Tests/Mediator/SenderContractTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  mediator-request-contracts)
    config=tests/mutation/stryker-mediator-request-contracts.json
    test_classes=(Arquitectura.Tests.Host.RequestResultHttpResultsTests Arquitectura.Tests.Mediator.RequestMarkerContractTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Abstractions/Mediator/{IRequest,IRequestHandler,IPipelineBehavior,ISender,RequestError,ResultRequestExtensions,Unit,PipelineMarkers}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.AspNetCore/{ResultStatus,ResultHttpResults,RequestResultHttpResults}.cs
      BuildingBlocks/BuildingBlocks.AspNetCore/BuildingBlocks.AspNetCore.csproj
      Arquitectura.Tests/Host/RequestResultHttpResultsTests.cs
      Arquitectura.Tests/Mediator/RequestMarkerContractTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  organization-context-contracts)
    config=tests/mutation/stryker-organization-context-contracts.json
    test_classes=(Arquitectura.Tests.Modules.OrganizationAccessTests)
    scope_files=(Modules/Organizations/Modules.Organizations/Features/{OrganizationQueryHandlers,OrganizationAccess}.cs
      Modules/Organizations/Modules.Organizations/Contracts/OrganizationQueries.cs
      Modules/Organizations/Modules.Organizations/Persistence/IOrganizationRepository.cs
      Modules/Organizations/Modules.Organizations/Errors/OrganizationErrors.cs
      Modules/Organizations/Modules.Organizations/Modules.Organizations.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Identity/{IOrganizationAccess,ICurrentUser}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Mediator/{IRequest,IRequestHandler,RequestError,ResultRequestExtensions,PipelineMarkers}.cs
      Arquitectura.Tests/Modules/OrganizationAccessTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json
      tests/TestcontainersPilot/packages.lock.json .editorconfig)
    ;;
  job-scheduling-abstraction-contracts)
    config=tests/mutation/stryker-job-scheduling-abstraction-contracts.json
    test_classes=(Arquitectura.Tests.Jobs.JobsAbstractionTests Arquitectura.Tests.Jobs.JobAttributeContractTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Abstractions/Jobs/{BackgroundJobEventExcludedAttribute,BackgroundJobRetryAttribute,DisableConcurrentJobExecutionAttribute,IBackgroundJobQueue,IRecurringJobScheduler}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Infrastructure/Jobs/{BackgroundJobFilterProvider,HangfireBackgroundJobQueue,HangfireRecurringJobScheduler,JobServiceCollectionExtensions,UnavailableBackgroundJobQueue,UnavailableRecurringJobScheduler}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      Arquitectura.Tests/Jobs/{JobsAbstractionTests,JobAttributeContractTests}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  shared-error-factory-contracts)
    config=tests/mutation/stryker-shared-error-factory-contracts.json
    test_classes=(Arquitectura.Tests.Errors.SharedErrorFactoryContractTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Abstractions/Errors/{CommonErrors,DocumentFileErrors,ImportErrors,PdfReportErrors,ScaledNumberErrors}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Errors/SharedErrorFactoryContractTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  datatable-wire-defaults)
    config=tests/mutation/stryker-datatable-wire-defaults.json
    test_classes=(Arquitectura.Tests.Modules.DataTableGridDataTests Arquitectura.Tests.Modules.DataTablePreferencesTests Arquitectura.Tests.Modules.DataTableViewsTests Arquitectura.Tests.Modules.DataTableWireDefaultTests)
    scope_files=(Modules/DataTable/Modules.DataTable/Contracts/{DataTableQueryDtos,DataTablePreferencesDtos,DataTableViewDtos,DataTableDefinitionDtos,DataTableLimits,DataTableOperators,GroupByJsonConverter,DataTableRequests,DataTableDtos}.cs
      Modules/DataTable/Modules.DataTable/Modules.DataTable.csproj
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/{DataTableQueryRules,DataTableGroupByRules,DataTablePreferencesRules,DataTableViewRules,DataTableValidators}.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/{DataTableGridDataHandlers,DataTablePreferencesHandlers,DataTableViewsHandlers}.cs
      Modules/DataTable/Modules.DataTable/Errors/DataTableErrors.cs
      Modules/DataTable/Modules.DataTable/Persistence/IDataTableRepository.cs
      Arquitectura.Tests/Modules/{DataTableGridDataTests,DataTablePreferencesTests,DataTableViewsTests,DataTableWireDefaultTests,GridDataTestDoubles}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json
      tests/TestcontainersPilot/packages.lock.json .editorconfig)
    ;;
  document-metadata-policy)
    config=tests/mutation/stryker-document-metadata-policy.json
    test_classes=(Arquitectura.Tests.Documents.DocumentMetadataPolicyTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Abstractions/Documents/IPrivateDocumentFileStore.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/DocumentFileErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Documents/{DocumentMetadataPolicyTests,PrivateDocumentFileStoreTests}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  identity-access-abstractions)
    config=tests/mutation/stryker-identity-access-abstractions.json
    test_classes=(Arquitectura.Tests.Modules.OrganizationAccessTests Arquitectura.Tests.Modules.OrganizationRbacTests Arquitectura.Tests.Identity.IdentityAccessContractTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Abstractions/Identity/{ICurrentUser,IOrganizationAccess,IOrganizationPermissionAccess}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/CommonErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Modules/Organizations/Modules.Organizations/Features/{OrganizationAccess,OrganizationRbac,OrganizationRbacHandlers}.cs
      Modules/Organizations/Modules.Organizations/Modules.Organizations.csproj
      Arquitectura.Tests/Modules/{OrganizationAccessTests,OrganizationRbacTests}.cs
      Arquitectura.Tests/Identity/IdentityAccessContractTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  datatable-definition-provider-contracts)
    config=tests/mutation/stryker-datatable-definition-provider-contracts.json
    test_classes=(Arquitectura.Tests.Modules.DataTableDefinitionTests Arquitectura.Tests.Modules.DataTableValidatorBoundaryTests Arquitectura.Tests.Modules.DataTableGridDataTests)
    scope_files=(Modules/DataTable/Modules.DataTable/Contracts/DataTableDefinitionDtos.cs
      Modules/DataTable/Modules.DataTable/Contracts/DataTableLimits.cs
      Modules/DataTable/Modules.DataTable/Providers/IGridDataProvider.cs
      Modules/DataTable/Modules.DataTable/Providers/IGridDataProviderRegistry.cs
      Modules/DataTable/Modules.DataTable/Modules.DataTable.csproj
      Modules/DataTable/Modules.DataTable/Contracts/DataTableOperators.cs
      Modules/DataTable/Modules.DataTable/Contracts/DataTablePreferencesDtos.cs
      Modules/DataTable/Modules.DataTable/Contracts/DataTableViewDtos.cs
      Modules/DataTable/Modules.DataTable/Contracts/DataTableDtos.cs
      Modules/DataTable/Modules.DataTable/Contracts/DataTableRequests.cs
      Modules/DataTable/Modules.DataTable/Contracts/GroupByJsonConverter.cs
      Modules/DataTable/Modules.DataTable/Contracts/DataTableQueryDtos.cs
      Modules/DataTable/Modules.DataTable/Providers/GridAccessPolicy.cs
      Modules/DataTable/Modules.DataTable/Providers/GridAggregatePlan.cs
      Modules/DataTable/Modules.DataTable/Providers/GridDataProviderRegistry.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableViewsHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableDefinitionHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableExportStatusHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableGridDataHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTablePreferencesHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableViewRules.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableGroupByRules.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableExportShapeRules.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTablePreferencesRules.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableQueryRules.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableValidators.cs
      Modules/DataTable/Modules.DataTable/Errors/DataTableErrors.cs
      Modules/DataTable/Modules.DataTable/Persistence/IExportFileStorage.cs
      Modules/DataTable/Modules.DataTable/Persistence/ExportFilterPayload.cs
      Modules/DataTable/Modules.DataTable/Persistence/IDataTableRepository.cs
      Modules/DataTable/Modules.DataTable/Persistence/ExportModels.cs
      Arquitectura.Tests/Modules/DataTableDefinitionTests.cs
      Arquitectura.Tests/Modules/DataTableValidatorBoundaryTests.cs
      Arquitectura.Tests/Modules/DataTableGridDataTests.cs
      Arquitectura.Tests/Modules/GridDataTestDoubles.cs
      Arquitectura.Tests/packages.lock.json
      Arquitectura.Host/packages.lock.json
      Arquitectura.AppHost/packages.lock.json
      tests/TestcontainersPilot/packages.lock.json
      .editorconfig)
    ;;
  authorized-document-read-contracts)
    config=tests/mutation/stryker-authorized-document-read-contracts.json
    test_classes=(Arquitectura.Tests.Documents.DocumentServiceTests Arquitectura.Tests.Documents.PdfReportSourceReaderTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Abstractions/Documents/{IAuthorizedDocumentReader,IPrivateDocumentFileStore}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Requests/IAuthorizedLabRequestReportReader.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Identity/{ICurrentUser,IOrganizationPermissionAccess}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/{CommonErrors,DocumentFileErrors}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Modules/Documents/Modules.Documents/Features/DocumentService.cs
      Modules/Documents/Modules.Documents/Modules.Documents.csproj
      Modules/LabRequests/Modules.LabRequests.Infrastructure/Persistence/LabRequestReportReader.cs
      Modules/LabRequests/Modules.LabRequests.Infrastructure/Modules.LabRequests.Infrastructure.csproj
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      Arquitectura.Tests/Documents/{DocumentServiceTests,PdfReportSourceReaderTests}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  datatable-export-worker-execution)
    config=tests/mutation/stryker-datatable-export-worker-execution.json
    test_classes=(Arquitectura.Tests.Modules.DataTableExportContractTests Arquitectura.Tests.Modules.DataTableExportWorkerContractTests Arquitectura.Tests.Modules.LabRequestScopedExportWorkerContractTests Arquitectura.Tests.Modules.DataTableExportMemoryExecutionTests)
    scope_files=(Modules/DataTable/Modules.DataTable.Infrastructure/Jobs/DataTableExportJob.cs
      Modules/DataTable/Modules.DataTable.Infrastructure/Modules.DataTable.Infrastructure.csproj
      Modules/DataTable/Modules.DataTable/Modules.DataTable.csproj
      Modules/DataTable/Modules.DataTable/Contracts/{DataTableDefinitionDtos,DataTableDtos,DataTableLimits,DataTableOperators,DataTableQueryDtos,DataTableRequests,DataTableViewDtos,GroupByJsonConverter}.cs
      Modules/DataTable/Modules.DataTable/Persistence/{IDataTableRepository,ExportModels,ExportFilterPayload,IExportFileStorage}.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/{DataTableQueryRules,DataTableValidators,DataTableGroupByRules}.cs
      Modules/DataTable/Modules.DataTable/Errors/DataTableErrors.cs
      Modules/DataTable/Modules.DataTable/Providers/{GridDataProviderRegistry,GridAccessPolicy,IGridDataProvider,IGridDataProviderRegistry}.cs
      Modules/DataTable/Modules.DataTable/Scoped/{LabRequestGridAccess,LabRequestGridErrors,LabRequestGridQueryRules,ILabRequestGridRepository}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Jobs/DurableJobTrace.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Jobs/{BackgroundJobRetryAttribute,DisableConcurrentJobExecutionAttribute}.cs
      Arquitectura.Tests/Persistence/RepositoryFailureClassificationTests.cs
      Arquitectura.Tests/Modules/{DataTableExportContractTests,DataTableExportWorkerContractTests,LabRequestScopedExportWorkerContractTests,DataTableExportMemoryExecutionTests,DataTableExportTests,LabRequestScopedExportTests,GridDataTestDoubles}.cs
      .editorconfig Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json)
    ;;
  datatable-export-port-contracts)
    config=tests/mutation/stryker-datatable-export-port-contracts.json
    test_classes=(Arquitectura.Tests.Modules.DataTableExportContractTests Arquitectura.Tests.Modules.LabRequestScopedExportContractTests)
    scope_files=(Modules/DataTable/Modules.DataTable/Errors/DataTableErrors.cs
      Modules/DataTable/Modules.DataTable/Persistence/ExportModels.cs
      Modules/DataTable/Modules.DataTable/Persistence/IDataTableRepository.cs
      Modules/DataTable/Modules.DataTable/Persistence/IExportFileStorage.cs
      Modules/DataTable/Modules.DataTable/Jobs/IExportJobQueue.cs
      Modules/DataTable/Modules.DataTable/Modules.DataTable.csproj
      Modules/DataTable/Modules.DataTable/Contracts/DataTableDefinitionDtos.cs
      Modules/DataTable/Modules.DataTable/Contracts/DataTableDtos.cs
      Modules/DataTable/Modules.DataTable/Contracts/DataTableLimits.cs
      Modules/DataTable/Modules.DataTable/Contracts/DataTableOperators.cs
      Modules/DataTable/Modules.DataTable/Contracts/DataTablePreferencesDtos.cs
      Modules/DataTable/Modules.DataTable/Contracts/DataTableQueryDtos.cs
      Modules/DataTable/Modules.DataTable/Contracts/DataTableRequests.cs
      Modules/DataTable/Modules.DataTable/Contracts/DataTableViewDtos.cs
      Modules/DataTable/Modules.DataTable/Contracts/GroupByJsonConverter.cs
      Modules/DataTable/Modules.DataTable/Providers/GridAccessPolicy.cs
      Modules/DataTable/Modules.DataTable/Providers/GridAggregatePlan.cs
      Modules/DataTable/Modules.DataTable/Providers/GridDataProviderRegistry.cs
      Modules/DataTable/Modules.DataTable/Providers/IGridDataProvider.cs
      Modules/DataTable/Modules.DataTable/Providers/IGridDataProviderRegistry.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableDefinitionHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableExportStatusHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableGridDataHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTablePreferencesHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Handlers/DataTableViewsHandlers.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableExportShapeRules.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableGroupByRules.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTablePreferencesRules.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableQueryRules.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableValidators.cs
      Modules/DataTable/Modules.DataTable/Features/DataTable/Validators/DataTableViewRules.cs
      Modules/DataTable/Modules.DataTable/Persistence/ExportFilterPayload.cs
      Modules/DataTable/Modules.DataTable/Scoped/ILabRequestGridRepository.cs
      Modules/DataTable/Modules.DataTable/Scoped/LabRequestGridAccess.cs
      Modules/DataTable/Modules.DataTable/Scoped/LabRequestGridErrors.cs
      Modules/DataTable/Modules.DataTable/Scoped/LabRequestGridQueryRules.cs
      Modules/DataTable/Modules.DataTable/Scoped/LabRequestGridService.cs
      Arquitectura.Tests/Modules/DataTableExportContractTests.cs
      Arquitectura.Tests/Modules/LabRequestScopedExportContractTests.cs
      Arquitectura.Tests/Modules/DataTableExportTests.cs
      Arquitectura.Tests/Modules/LabRequestScopedExportTests.cs
      Arquitectura.Tests/Modules/VerifierNestedFilterProbes.cs
      Arquitectura.Tests/Modules/GridDataTestDoubles.cs
      Arquitectura.Tests/Persistence/RepositoryFailureClassificationTests.cs
      Arquitectura.Tests/packages.lock.json
      Arquitectura.Host/packages.lock.json
      Arquitectura.AppHost/packages.lock.json
      tests/TestcontainersPilot/packages.lock.json
      .editorconfig)
    ;;
  notification-event-contracts)
    config=tests/mutation/stryker-notification-event-contracts.json
    test_classes=(Arquitectura.Tests.Modules.OrganizationInboxTests Arquitectura.Tests.Notifications.EmailTemplateRendererTests Arquitectura.Tests.Notifications.JobLifecycleEmailTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Abstractions/Jobs/LabRequestOutboxEvent.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Notifications/{FailureAlert,JobLifecycleEvent}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Infrastructure/Notifications/{EmailTemplateRenderer,EmailNotificationOptions,FailureAlertEmail,JobLifecycleEmail}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      Modules/Notifications/Modules.Notifications.Infrastructure/Jobs/LabNotificationOutboxConsumer.cs
      Modules/Notifications/Modules.Notifications.Infrastructure/Modules.Notifications.Infrastructure.csproj
      Arquitectura.Tests/Modules/OrganizationInboxTests.cs
      Arquitectura.Tests/Notifications/NotificationsTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  documents-output-contracts)
    config=tests/mutation/stryker-documents-output-contracts.json
    test_classes=(Arquitectura.Tests.Documents.DocumentServiceTests Arquitectura.Tests.Documents.PdfReportJobServiceTests)
    scope_files=(Modules/Documents/Modules.Documents/Contracts/DocumentContracts.cs
      Modules/Documents/Modules.Documents/Contracts/PdfReportJobContracts.cs
      Modules/Documents/Modules.Documents/Errors/DocumentErrors.cs
      Modules/Documents/Modules.Documents/Persistence/IDocumentRepository.cs
      Modules/Documents/Modules.Documents/Persistence/IPdfReportJobRepository.cs
      Modules/Documents/Modules.Documents/Modules.Documents.csproj
      Modules/Documents/Modules.Documents/Features/DocumentService.cs
      Modules/Documents/Modules.Documents/Features/PdfReportJobService.cs
      Modules/Documents/Modules.Documents/Errors/PdfReportJobErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Documents/IPrivateDocumentFileStore.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Documents/IAuthorizedDocumentReader.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/CommonErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/DocumentFileErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Identity/ICurrentUser.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Identity/IOrganizationPermissionAccess.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Modules/Documents/Modules.Documents.Api/Modules.Documents.Api.csproj
      Modules/Documents/Modules.Documents.Infrastructure/Modules.Documents.Infrastructure.csproj
      Arquitectura.Tests/Documents/DocumentServiceTests.cs
      Arquitectura.Tests/Documents/PdfReportJobServiceTests.cs
      Arquitectura.Tests/packages.lock.json
      Arquitectura.Host/packages.lock.json
      Arquitectura.AppHost/packages.lock.json
      tests/TestcontainersPilot/packages.lock.json
      .editorconfig)
    ;;
  persistence-cache-port-contracts)
    config=tests/mutation/stryker-persistence-cache-port-contracts.json
    test_classes=(Arquitectura.Tests.Caching.RedisCacheServiceTests Arquitectura.Tests.Caching.RedisCacheFailureBoundaryTests Arquitectura.Tests.Persistence.UnitOfWorkBoundaryTests Arquitectura.Tests.Persistence.DbConnectionFactoryTests Arquitectura.Tests.Persistence.InfrastructurePortOptionsTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Abstractions/Caching/IDistributedCacheService.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Persistence/IDbConnectionFactory.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      BuildingBlocks/BuildingBlocks.Infrastructure/Caching/RedisCacheService.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Persistence/{UnitOfWork,DbConnectionFactory}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      Arquitectura.Tests/Caching/{RedisCacheServiceTests,RedisCacheFailureBoundaryTests}.cs
      Arquitectura.Tests/Persistence/{UnitOfWorkBoundaryTests,DbConnectionFactoryTests,InfrastructurePortOptionsTests,RepositoryFailureClassificationTests,LabRequestSqlFixture}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  host-correlation-middleware)
    config=tests/mutation/stryker-host-correlation-middleware.json
    test_classes=(Arquitectura.Tests.Host.CorrelationIdMiddlewareTests)
    scope_files=(Arquitectura.Host/Web/Middleware/CorrelationIdMiddleware.cs
      Arquitectura.Host/Arquitectura.Host.csproj
      Arquitectura.Tests/Host/CorrelationIdMiddlewareTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  document-scope-capability-contracts)
    config=tests/mutation/stryker-document-scope-capability-contracts.json
    test_classes=(Arquitectura.Tests.Persistence.LabRequestTraceRepositoryTests Arquitectura.Tests.Documents.DocumentScopeCapabilityTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Abstractions/Documents/{IDocumentTraceScope,IPrivateDocumentFileStore}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Jobs/IPdfReportJobScope.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Modules/Documents/Modules.Documents.Infrastructure/Persistence/DocumentTraceScope.cs
      Modules/Documents/Modules.Documents.Infrastructure/Jobs/PdfReportJobScope.cs
      Modules/Documents/Modules.Documents.Infrastructure/Modules.Documents.Infrastructure.csproj
      Modules/LabRequests/Modules.LabRequests.Infrastructure/Persistence/{LabRequestTraceRepository,LabRequestCorrelation}.cs
      Modules/LabRequests/Modules.LabRequests.Infrastructure/Modules.LabRequests.Infrastructure.csproj
      Arquitectura.Tests/Persistence/{LabRequestTraceRepositoryTests,LabRequestSqlFixture,RepositoryFailureClassificationTests}.cs
      Arquitectura.Tests/Documents/DocumentScopeCapabilityTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  weather-wire-cache-contracts)
    config=tests/mutation/stryker-weather-wire-cache-contracts.json
    test_classes=(Arquitectura.Tests.Modules.WeatherForecastHandlerTests Arquitectura.Tests.Modules.WeatherForecastMapperTests Arquitectura.Tests.Modules.WeatherWireContractTests)
    scope_files=(Modules/Weather/Modules.Weather/Contracts/{WeatherCommands,WeatherDtos,WeatherQueries}.cs
      Modules/Weather/Modules.Weather/Errors/WeatherErrors.cs Modules/Weather/Modules.Weather/Persistence/IWeatherForecastRepository.cs
      Modules/Weather/Modules.Weather/Features/Weather/{WeatherVersion.cs,Handlers/WeatherForecastHandlers.cs,Mapping/WeatherForecastMapper.cs}
      Modules/Weather/Modules.Weather/Modules.Weather.csproj
      Arquitectura.Tests/Modules/{WeatherForecastHandlerTests,WeatherForecastMapperTests,WeatherWireContractTests}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  organization-settings-series-contracts)
    config=tests/mutation/stryker-organization-settings-series-contracts.json
    test_classes=(Arquitectura.Tests.Modules.OrganizationSettingsTests Arquitectura.Tests.Modules.DocumentSeriesTests)
    scope_files=(Modules/Organizations/Modules.Organizations/Contracts/OrganizationSettingsContracts.cs
      Modules/Organizations/Modules.Organizations/Contracts/DocumentSeriesContracts.cs
      Modules/Organizations/Modules.Organizations/Errors/OrganizationSettingsErrors.cs
      Modules/Organizations/Modules.Organizations/Errors/DocumentSeriesErrors.cs
      Modules/Organizations/Modules.Organizations/Persistence/IOrganizationSettingsRepository.cs
      Modules/Organizations/Modules.Organizations/Persistence/IDocumentSeriesRepository.cs
      Modules/Organizations/Modules.Organizations/Modules.Organizations.csproj
      Modules/Organizations/Modules.Organizations/Features/OrganizationSettingsService.cs
      Modules/Organizations/Modules.Organizations/Features/OrganizationSettingsHandlers.cs
      Modules/Organizations/Modules.Organizations/Features/DocumentSeriesService.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/CommonErrors.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Identity/ICurrentUser.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Identity/IOrganizationPermissionAccess.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Modules/LabRequests/Modules.LabRequests/Features/LabRequestValidators.cs
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      Arquitectura.Tests/Modules/OrganizationSettingsTests.cs
      Arquitectura.Tests/Modules/DocumentSeriesTests.cs
      Arquitectura.Tests/packages.lock.json
      Arquitectura.Host/packages.lock.json
      Arquitectura.AppHost/packages.lock.json
      tests/TestcontainersPilot/packages.lock.json
      .editorconfig)
    ;;
  labrequest-lifecycle-contracts)
    config=tests/mutation/stryker-labrequest-lifecycle-contracts.json
    test_classes=(Arquitectura.Tests.Modules.LabRequestSubmissionTests Arquitectura.Tests.Modules.LabRequestTransitionTests Arquitectura.Tests.Modules.LabRequestHistoryTests)
    scope_files=(Modules/LabRequests/Modules.LabRequests/Contracts/{LabRequestSubmitContracts,LabRequestTransitionContracts,LabRequestAuditContracts}.cs
      Modules/LabRequests/Modules.LabRequests/Persistence/{ILabRequestSubmissionRepository,ILabRequestTransitionRepository,ILabRequestRepository}.cs
      Modules/LabRequests/Modules.LabRequests/Features/{LabRequestSubmission,LabRequestTransition,LabRequestService,LabRequestValidators,LabRequestAuditHandlers}.cs
      Modules/LabRequests/Modules.LabRequests/Errors/LabRequestErrors.cs
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Modules/{LabRequestSubmissionTests,LabRequestTransitionTests,LabRequestHistoryTests}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  documents-composition-scope)
    config=tests/mutation/stryker-documents-composition-scope.json
    test_classes=(Arquitectura.Tests.Documents.DocumentsCompositionTests)
    scope_files=(Modules/Documents/Modules.Documents.Infrastructure/DependencyInjection/DocumentsModuleExtensions.cs
      Modules/Documents/Modules.Documents.Infrastructure/Jobs/{PdfReportJobScope,PdfReportJob,PdfReportDispatchService,DocumentRecoveryService}.cs
      Modules/Documents/Modules.Documents.Infrastructure/Persistence/{DocumentTraceScope,DocumentRepository,PdfReportJobRepository}.cs
      Modules/Documents/Modules.Documents.Infrastructure/Modules.Documents.Infrastructure.csproj
      Modules/Documents/Modules.Documents/Modules.Documents.csproj
      Modules/Documents/Modules.Documents/Contracts/{DocumentContracts,PdfReportJobContracts}.cs
      Modules/Documents/Modules.Documents/Features/{DocumentService,PdfReportJobService}.cs
      Modules/Documents/Modules.Documents/Persistence/{IDocumentRepository,IPdfReportJobRepository}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Documents/{IPrivateDocumentFileStore,IAuthorizedDocumentReader,IDocumentTraceScope}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Jobs/IPdfReportJobScope.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Errors/DocumentFileErrors.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Documents/{PrivateDocumentStorageOptions,PrivateDocumentFileStore}.cs
      Arquitectura.Tests/Documents/DocumentsCompositionTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  global-exception-handler-rfc9457)
    config=tests/mutation/stryker-global-exception-handler-rfc9457.json
    test_classes=(Arquitectura.Tests.Host.GlobalExceptionHandlerTests)
    scope_files=(Arquitectura.Host/Web/Middleware/GlobalExceptionHandler.cs
      Arquitectura.Host/Arquitectura.Host.csproj BuildingBlocks/BuildingBlocks.Abstractions/Notifications/FailureAlert.cs
      Arquitectura.Tests/Host/GlobalExceptionHandlerTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  organization-work-context-records)
    config=tests/mutation/stryker-organization-work-context-records.json
    test_classes=(Arquitectura.Tests.Modules.WorkContextRecordContractTests)
    scope_files=(Modules/Organizations/Modules.Organizations/Contracts/WorkContextContracts.cs
      Modules/Organizations/Modules.Organizations/Persistence/IWorkContextRepository.cs
      Modules/Organizations/Modules.Organizations/Modules.Organizations.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Mediator/IRequest.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Modules/WorkContextRecordContractTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  weather-composition-registration)
    config=tests/mutation/stryker-weather-composition-registration.json
    test_classes=(Arquitectura.Tests.Modules.WeatherModuleRegistrationTests)
    scope_files=(Modules/Weather/Modules.Weather.Infrastructure/DependencyInjection/WeatherModuleExtensions.cs
      Modules/Weather/Modules.Weather.Infrastructure/{Modules.Weather.Infrastructure.csproj,Persistence/WeatherForecastRepository.cs,Jobs/WeatherForecastJobs.cs}
      Modules/Weather/Modules.Weather/Modules.Weather.csproj
      Modules/Weather/Modules.Weather/Contracts/{WeatherCommands,WeatherDtos,WeatherQueries}.cs
      Modules/Weather/Modules.Weather/Features/Weather/Validators/WeatherForecastValidators.cs
      Modules/Weather/Modules.Weather/Persistence/IWeatherForecastRepository.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/DependencyInjection/{ContractValidationServiceCollectionExtensions,MediatorResilienceServiceCollectionExtensions}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Modules/WeatherModuleRegistrationTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  notification-noop-contracts)
    config=tests/mutation/stryker-notification-noop-contracts.json
    test_classes=(Arquitectura.Tests.Notifications.NotificationNoopContractTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/Notifications/NullFailureAlertQueue.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Notifications/NullJobLifecycleEventQueue.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/Notifications/IEmailSender.cs
      BuildingBlocks/BuildingBlocks.Abstractions/Notifications/{FailureAlert,JobLifecycleEvent}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Notifications/NotificationNoopContractTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  document-infrastructure-data-contracts)
    config=tests/mutation/stryker-document-infrastructure-data-contracts.json
    test_classes=(Arquitectura.Tests.Documents.DocumentInfrastructureDataContractTests)
    scope_files=(BuildingBlocks/BuildingBlocks.Infrastructure/Documents/{PdfReport,PrivateDocumentStorageOptions}.cs
      BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj
      Arquitectura.Tests/Documents/DocumentInfrastructureDataContractTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  labrequest-record-contracts)
    config=tests/mutation/stryker-labrequest-record-contracts.json
    test_classes=(Arquitectura.Tests.Modules.LabRequestRecordContractTests)
    scope_files=(Modules/LabRequests/Modules.LabRequests/Contracts/{LabRequestContracts,LabRequestTraceContracts,LabCustomFieldContracts}.cs
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Mediator/IRequest.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Modules/LabRequestRecordContractTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  labrequest-error-factory-contracts)
    config=tests/mutation/stryker-labrequest-error-factory-contracts.json
    test_classes=(Arquitectura.Tests.Modules.LabRequestErrorFactoryContractTests)
    scope_files=(Modules/LabRequests/Modules.LabRequests/Errors/LabCustomFieldErrors.cs
      Modules/LabRequests/Modules.LabRequests/Errors/LabRequestOutboxErrors.cs
      Modules/LabRequests/Modules.LabRequests/Modules.LabRequests.csproj
      Arquitectura.Tests/Modules/LabRequestErrorFactoryContractTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  notification-wire-record-contracts)
    config=tests/mutation/stryker-notification-wire-record-contracts.json
    test_classes=(Arquitectura.Tests.Notifications.NotificationWireContractTests)
    scope_files=(Modules/Notifications/Modules.Notifications/Contracts/NotificationContracts.cs
      Modules/Notifications/Modules.Notifications/Modules.Notifications.csproj
      Arquitectura.Tests/Notifications/NotificationWireContractTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  organization-job-records)
    config=tests/mutation/stryker-organization-job-records.json
    test_classes=(Arquitectura.Tests.OrganizationJobs.OrganizationJobRecordContractTests)
    scope_files=(Modules/Organizations/Modules.Organizations/Contracts/OrganizationJobContracts.cs
      Modules/Organizations/Modules.Organizations/Modules.Organizations.csproj
      Arquitectura.Tests/OrganizationJobs/OrganizationJobRecordContractTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  organization-job-panel-composition)
    config=tests/mutation/stryker-organization-job-panel-composition.json
    test_classes=(Arquitectura.Tests.Host.OrganizationJobPanelDescriptorContractTests)
    scope_files=(Modules/Organizations/Modules.Organizations.Infrastructure/DependencyInjection/{OrganizationJobPanelModuleExtensions,OrganizationJobPanelOptions}.cs
      Modules/Organizations/Modules.Organizations.Infrastructure/Persistence/OrganizationJobPanelRepository.cs
      Modules/Organizations/Modules.Organizations.Infrastructure/Modules.Organizations.Infrastructure.csproj
      Modules/Organizations/Modules.Organizations/Modules.Organizations.csproj
      Modules/Organizations/Modules.Organizations/Contracts/OrganizationJobContracts.cs
      Modules/Organizations/Modules.Organizations/Features/OrganizationJobPanel.cs
      Modules/Organizations/Modules.Organizations/Persistence/IOrganizationJobPanelRepository.cs
      Arquitectura.Tests/Host/{CompositionDescriptorContractTests,OrganizationJobPanelDescriptorContractTests}.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  weather-scheduler-contract)
    config=tests/mutation/stryker-weather-scheduler-contract.json
    test_classes=(Arquitectura.Tests.Jobs.WeatherScheduleContractTests)
    scope_files=(Modules/Weather/Modules.Weather.Infrastructure/Jobs/WeatherForecastJobs.cs
      Modules/Weather/Modules.Weather.Infrastructure/Modules.Weather.Infrastructure.csproj
      Modules/Weather/Modules.Weather/Modules.Weather.csproj
      BuildingBlocks/BuildingBlocks.Abstractions/Jobs/{IRecurringJobScheduler,BackgroundJobRetryAttribute,DisableConcurrentJobExecutionAttribute}.cs
      BuildingBlocks/BuildingBlocks.Abstractions/BuildingBlocks.Abstractions.csproj
      Arquitectura.Tests/Jobs/WeatherScheduleContractTests.cs
      Arquitectura.Tests/packages.lock.json Arquitectura.Host/packages.lock.json Arquitectura.AppHost/packages.lock.json .editorconfig)
    ;;
  *) echo 'Unknown mutation shard; use an allowlisted choice' >&2; exit 1 ;;
esac
checkout="${GITHUB_WORKSPACE:?}"
out="${RUNNER_TEMP:?}/stryker-pilot-report"
tmp="$RUNNER_TEMP/stryker-pilot"
root="$tmp/source"
mkdir -p "$out" "$tmp/feed" "$tmp/home" "$tmp/tool" "$tmp/tool-packages" "$tmp/app-packages" "$tmp/http-cache" "$root"
cd "$checkout"
test -z "$(git status --porcelain --untracked-files=no)"
test -z "$(git config --local --get-regexp 'http\..*\.extraheader' || true)"
git rev-parse HEAD > "$out/checkout.sha"
printf '%s\n' "$scope" > "$out/scope.txt"
# Authorized temporary pilot only; review/update before expiry or any newer stable release.
[[ "$(date -u +%F)" < "2027-01-27" ]] || { echo "Tool-only risk exception expired; review #251"; exit 1; }
curl --fail --silent --show-error --max-time 60 https://api.nuget.org/v3-flatcontainer/dotnet-stryker/index.json |
  jq -e '[.versions[]|select(test("^[0-9]+\\.[0-9]+\\.[0-9]+$"))]|last=="5.2.0"' >/dev/null

# Trusted immutable source snapshot, outside any Git repository. The native
# tool never sees a repository/graph, submodule, symlink, patch or remote.
git ls-tree -r HEAD | awk '$1!="100644" && $1!="100755" { print; bad=1 } END{exit bad}'
git archive --format=tar HEAD | tar -xf - -C "$root" --no-same-owner
test -z "$(find "$root" \( -name .git -o -type l \) -print -quit)"
if git -C "$root" rev-parse --is-inside-work-tree >/dev/null 2>&1; then exit 1; fi
cd "$root"
for file in "${scope_files[@]}" "$config" Arquitectura.Tests/Arquitectura.Tests.csproj global.json Directory.Build.props Directory.Packages.props; do
  cmp "$checkout/$file" "$root/$file"
done
find . -type f -print0 | sort -z | xargs -0 sha256sum > "$tmp/source-files.sha256"
printf 'Trusted Git archive outside repository; no symlinks or submodules; all archived file hashes checked after run.\n' > "$out/isolation.txt"

export DOTNET_CLI_HOME="$tmp/home" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
dotnet --list-sdks | tee "$out/sdk.txt"
dotnet --list-runtimes | tee "$out/runtimes.txt"
dotnet --version | grep -Fx 11.0.101
grep -q '^Microsoft.NETCore.App 10.0.16 ' "$out/runtimes.txt"

# Exact signed upstream NuGet artifact. No repo/runtime PackageReference or mutable tool update.
pkg="$tmp/feed/dotnet-stryker.5.2.0.nupkg"
curl --fail --silent --show-error --max-time 120 \
  https://api.nuget.org/v3-flatcontainer/dotnet-stryker/5.2.0/dotnet-stryker.5.2.0.nupkg -o "$pkg"
echo "a5085504e781020f9f9096321c4d79aed586714bef4df7879526df90f07846b2  $pkg" | sha256sum --check
sha256sum "$pkg" > "$out/package.sha256"
dotnet nuget verify --all "$pkg" | tee "$out/signature.txt"

# Audit the actual bundled managed graph, not the empty tool nuspec dependency list.
unzip -p "$pkg" tools/net10.0/any/Stryker.CLI.deps.json > "$out/tool.deps.json"
jq -e '.libraries["YamlDotNet/18.1.0"].type=="package" and .libraries["LibGit2Sharp.NativeBinaries/2.0.324"].type=="package"' "$out/tool.deps.json" >/dev/null
native="$(unzip -p "$pkg" tools/net10.0/any/runtimes/linux-x64/native/libgit2-5853918.so | sha256sum | cut -d' ' -f1)"
test "$native" = b7d3970367f22564902ec958d0bd4276627113a86cbae2a01c62baecfeff5cea
printf 'LibGit2Sharp.NativeBinaries 2.0.324 / libgit2 1.8.6\nSHA256 %s\nKnown native findings: CVE-2026-154428, CVE-2026-154462, CVE-2026-5917 and vendor v1.8.8 release advisory inventory; see README.md (isolated tool-only risk, no Git inputs/access)\n' "$native" > "$out/native-advisory.txt"
jq '{queries: [.libraries | to_entries[] | select(.value.type=="package") | (.key|split("/")) | {package:{ecosystem:"NuGet",name:.[0]},version:.[1]}]}' "$out/tool.deps.json" > "$out/osv-queries.json"
test "$(jq '.queries|length' "$out/osv-queries.json")" = 77
# Exact 5.2.0 source libman.json pins HTML reporter mutation-testing-elements 3.9.0;
# audit its previously verified npm graph too (metadata only, no new install).
jq --slurpfile reporter tests/mutation/reporter-dependencies.json '.queries += $reporter[0]' "$out/osv-queries.json" > "$out/all-osv-queries.json"
test "$(jq '.queries|length' "$out/all-osv-queries.json")" = 94
curl --fail --silent --show-error --max-time 60 -H 'Content-Type: application/json' --data-binary @"$out/all-osv-queries.json" https://api.osv.dev/v1/querybatch > "$out/osv-results.json"
jq -e '(.results|length)==94' "$out/osv-results.json" >/dev/null
jq --slurpfile queries "$out/all-osv-queries.json" '[.results | to_entries[] | . as $r | ($r.value.vulns // [])[] | {package:$queries[0].queries[$r.key].package.name,version:$queries[0].queries[$r.key].version,id:.id}]' "$out/osv-results.json" | tee "$out/managed-advisories.json"
# Fail new advisories. This exact exception never applies to the application's restore/audit.
jq -e '. == [{package:"YamlDotNet",version:"18.1.0",id:"GHSA-r5w3-c3gf-w53h"}]' "$out/managed-advisories.json" >/dev/null
# Native commit inventory is separate; OSV git ranges do not cover every
# vendor advisory, so the exact vendor v1.8.8 inventory remains documented.
printf '%s\n' '{"queries":[{"commit":"5853918c4c6a7b12f8becf4bd11ff4362ebb9020"}]}' > "$out/native-osv-query.json"
curl --fail --silent --show-error --max-time 60 -H 'Content-Type: application/json' --data-binary @"$out/native-osv-query.json" https://api.osv.dev/v1/querybatch > "$out/native-osv-result.json"
jq -e '(.results|length)==1 and ([.results[0].vulns[]?.id]|sort)==["CVE-2026-5917"]' "$out/native-osv-result.json" >/dev/null

# Install only the digest-verified upstream nupkg from a local feed.
cat > "$tmp/feed/NuGet.Config" <<EOF
<configuration><packageSources><clear/><add key="PinnedTool" value="$tmp/feed" /></packageSources></configuration>
EOF
NUGET_PACKAGES="$tmp/tool-packages" dotnet tool install dotnet-stryker --tool-path "$tmp/tool" --version 5.2.0 --configfile "$tmp/feed/NuGet.Config"
export NUGET_PACKAGES="$tmp/app-packages" NUGET_HTTP_CACHE_PATH="$tmp/http-cache"
# Preserve normal app security checks; audit before turning off external networking.
dotnet restore Arquitectura.Tests/Arquitectura.Tests.csproj --locked-mode --source https://api.nuget.org/v3/index.json -p:NuGetAudit=true -p:NuGetAuditMode=all -warnaserror:NU1900,NU1901,NU1902,NU1903,NU1904,NU1905
dotnet build Arquitectura.Tests/Arquitectura.Tests.csproj -c Release --no-restore

# Only localhost is enabled for MTP's local host. The untrusted-capability tool
# sees neither runner tokens/credentials nor external network; no remote Git,
# cloud baselines, dashboard, untrusted YAML, or real data.
offline() {
  sudo unshare --net -- bash -c '
    set -e
    ip link set lo up
    test "$(ip -o link show | wc -l)" = 1
    exec setpriv --reuid "$1" --regid "$2" --clear-groups env -i HOME="$3" PATH="$4" DOTNET_ROOT="$5" DOTNET_CLI_HOME="$3" NUGET_PACKAGES="$6" NUGET_HTTP_CACHE_PATH="$7" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 CI=true "${@:8}"
  ' bash "$(id -u)" "$(id -g)" "$tmp/home" "$PATH" "${DOTNET_ROOT:?}" "$NUGET_PACKAGES" "$NUGET_HTTP_CACHE_PATH" "$@"
}
dotnet tool list --tool-path "$tmp/tool" | tee "$out/stryker-version.txt"
grep -E "^dotnet-stryker[[:space:]]+5\.2\.0[[:space:]]" "$out/stryker-version.txt"
for class in "${test_classes[@]}"; do
  # Different directories prevent xUnit/MTP overwriting XML reports for the same assembly.
  offline dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release --no-build --no-restore --filter-class "$class" --report-xunit-xml --results-directory "$out/baseline/$class"
done
(
  cd Arquitectura.Tests
  offline "$tmp/tool/dotnet-stryker" --config-file "$root/$config" --skip-version-check --verbosity debug --output "$out/mutations" | tee "$out/stryker-run.log"
)
dotnet run --file tests/mutation/VerifyPilot.cs -- "$out" "$scope" "$root"
sha256sum --check --quiet "$tmp/source-files.sha256"
test -z "$(git -C "$checkout" status --porcelain --untracked-files=no)"
