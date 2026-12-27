import type { Exception } from './frontendArchitecture'

// Exact parser-observed debt at master b55ed2b, not folder exemptions.
// Delete the related entry when an edge is removed or becomes legal.
function withReason(reason: string, edges: string[]): Exception[] {
  return edges.map(edge => ({ edge, reason }))
}

export const legacyEdges: Exception[] = [
  ...withReason("Composition root still imports legacy screens, stores and services directly; replace with explicit module exports during FE-NAV.", [
    'type App.tsx -> services/weatherApi.ts',
    'value App.tsx -> components/jobs/OrganizationJobsPanel.tsx',
    'value App.tsx -> components/notifications/OrganizationInbox.tsx',
    'value App.tsx -> components/notifications/signalRInboxWakeTransport.ts',
    'value App.tsx -> components/organizations/DocumentSeriesPanel.tsx',
    'value App.tsx -> components/organizations/OrganizationSettingsPanel.tsx',
    'value App.tsx -> components/organizations/OrganizationWorkspace.tsx',
    'value App.tsx -> components/organizations/organizationScope.ts',
    'value App.tsx -> components/requests/LabRequestsWorkspace.tsx',
    'value App.tsx -> components/requests/OrganizationAuditPanel.tsx',
    'value App.tsx -> components/requests/OrganizationDashboardPanel.tsx',
    'value App.tsx -> pages/Login.tsx',
    'value App.tsx -> pages/WeatherForm.tsx',
    'value App.tsx -> pages/WeatherList.tsx',
    'value App.tsx -> services/labRequestAuditApi.ts',
    'value App.tsx -> services/labRequestDashboardApi.ts',
    'value App.tsx -> services/labRequestsApi.ts',
    'value App.tsx -> services/organizationJobsApi.ts',
    'value App.tsx -> services/organizationNotificationsApi.ts',
    'value App.tsx -> services/requestImportsApi.ts',
    'value App.tsx -> stores/authStore.ts',
    'value components/Header.tsx -> components/auth/ChangePasswordDialog.tsx',
    'value components/Header.tsx -> components/auth/OwnSessionsDialog.tsx',
    'value components/Header.tsx -> stores/authStore.ts',
    'value components/SessionQueryProvider.tsx -> stores/authStore.ts',
    'value components/workspace/RequestSearch.tsx -> components/organizations/organizationScope.ts',
    'value components/workspace/searchHits.ts -> services/organizationsApi.ts',
  ]),
  ...withReason("Legacy callers obtain the current session directly; migrate via the explicit technical auth/session contract, preserving in-memory credentials.", [
    'value components/common/RemoteRecordLookup.tsx -> stores/authStore.ts',
    'value components/data-grid/adapters/rest/dataTableRestAdapter.ts -> stores/authStore.ts',
    'value components/data-grid/hooks/gridHookOptions.ts -> stores/authStore.ts',
    'value components/data-grid/persistence/useGridPersistenceManager.ts -> stores/authStore.ts',
    'value components/notifications/signalRInboxWakeTransport.ts -> stores/authStore.ts',
    'value components/organizations/OrganizationInvitationAcceptance.tsx -> stores/authStore.ts',
    'value components/organizations/OrganizationScopeBoundary.tsx -> stores/authStore.ts',
    'value components/organizations/OrganizationWorkspace.tsx -> stores/authStore.ts',
    'value services/organizationsApi.ts -> stores/authStore.ts',
    'value services/weatherApi.ts -> stores/authStore.ts',
  ]),
  ...withReason("Legacy scope lease is still owned by Organizations; keep its authorization/cancellation behavior until a technical scope contract is extracted.", [
    'type components/notifications/useInboxWake.ts -> components/organizations/organizationScope.ts',
    'type services/labRequestTraceApi.ts -> components/organizations/organizationScope.ts',
    'type services/requestImportsApi.ts -> components/organizations/organizationScope.ts',
    'value components/data-grid/adapters/query/gridQueryKeys.ts -> components/organizations/organizationScope.ts',
    'value components/data-grid/adapters/rest/dataTableRestAdapter.ts -> components/organizations/organizationScope.ts',
    'value components/data-grid/hooks/gridHookOptions.ts -> components/organizations/organizationScope.ts',
    'value components/data-grid/persistence/organizationPersistence.ts -> components/organizations/organizationScope.ts',
    'value components/data-grid/persistence/useGridPersistenceManager.ts -> components/organizations/organizationScope.ts',
    'value components/jobs/OrganizationJobsPanel.tsx -> components/organizations/organizationScope.ts',
    'value components/jobs/jobsQueries.ts -> components/organizations/organizationScope.ts',
    'value components/jobs/useGeneratePdfJob.ts -> components/organizations/organizationScope.ts',
    'value components/notifications/OrganizationInbox.tsx -> components/organizations/organizationScope.ts',
    'value components/notifications/inboxQueries.ts -> components/organizations/organizationScope.ts',
    'value components/requests/CustomSchemaEditor.tsx -> components/organizations/organizationScope.ts',
    'value components/requests/ImportRequestsPanel.tsx -> components/organizations/organizationScope.ts',
    'value components/requests/LabRequestEditor.tsx -> components/organizations/organizationScope.ts',
    'value components/requests/LabRequestTracePanel.tsx -> components/organizations/organizationScope.ts',
    'value components/requests/LabRequestWorkflowActions.tsx -> components/organizations/organizationScope.ts',
    'value components/requests/LabRequestWorkflowHistory.tsx -> components/organizations/organizationScope.ts',
    'value components/requests/LabRequestsGrid.tsx -> components/organizations/organizationScope.ts',
    'value components/requests/LabRequestsWorkspace.tsx -> components/organizations/organizationScope.ts',
    'value components/requests/OrganizationAuditPanel.tsx -> components/organizations/organizationScope.ts',
    'value components/requests/OrganizationDashboardPanel.tsx -> components/organizations/organizationScope.ts',
    'value services/labRequestAuditApi.ts -> components/organizations/organizationScope.ts',
    'value services/labRequestTraceApi.ts -> components/organizations/organizationScope.ts',
    'value services/labRequestWorkflowApi.ts -> components/organizations/organizationScope.ts',
    'value services/labRequestsApi.ts -> components/organizations/organizationScope.ts',
    'value services/organizationJobsApi.ts -> components/organizations/organizationScope.ts',
    'value services/organizationNotificationsApi.ts -> components/organizations/organizationScope.ts',
    'value services/requestImportsApi.ts -> components/organizations/organizationScope.ts',
  ]),
  ...withReason("Legacy organization ID and scoped HTTP/Result helpers are still colocated; separate the technical contract/transport during FE-01.", [
    'type components/data-grid/persistence/keys.ts -> services/organizationsApi.ts',
    'type components/data-grid/persistence/syncManager.ts -> services/organizationsApi.ts',
    'type components/jobs/OrganizationJobsPanel.tsx -> services/organizationsApi.ts',
    'type components/jobs/useGeneratePdfJob.ts -> services/organizationsApi.ts',
    'type components/notifications/OrganizationInbox.tsx -> services/organizationsApi.ts',
    'type components/requests/CustomSchemaEditor.tsx -> services/organizationsApi.ts',
    'type components/requests/ImportRequestsPanel.tsx -> services/organizationsApi.ts',
    'type components/requests/LabRequestEditor.tsx -> services/organizationsApi.ts',
    'type components/requests/LabRequestWorkflowActions.tsx -> services/organizationsApi.ts',
    'value components/data-grid/components/export/selectedExport.ts -> services/organizationsApi.ts',
    'value components/data-grid/engine/selectionEngine.ts -> services/organizationsApi.ts',
    'value components/requests/LabRequestTracePanel.tsx -> services/organizationsApi.ts',
    'value components/requests/LabRequestsGrid.tsx -> services/organizationsApi.ts',
    'value components/requests/LabRequestsWorkspace.tsx -> services/organizationsApi.ts',
    'value components/requests/OrganizationDashboardPanel.tsx -> services/organizationsApi.ts',
    'value services/labRequestAuditApi.ts -> services/organizationsApi.ts',
    'value services/labRequestTraceApi.ts -> services/organizationsApi.ts',
    'value services/labRequestWorkflowApi.ts -> services/organizationsApi.ts',
    'value services/labRequestsApi.ts -> services/organizationsApi.ts',
    'value services/organizationJobsApi.ts -> services/organizationsApi.ts',
    'value services/organizationNotificationsApi.ts -> services/organizationsApi.ts',
    'value services/requestImportsApi.ts -> services/organizationsApi.ts',
  ]),
  ...withReason("Organization settings consumes the existing import contract; move to an explicit public feature collaboration.", [
    'value components/organizations/OrganizationSettingsPanel.tsx -> services/requestImportsApi.ts',
  ]),
  ...withReason("Organization settings composes the requests import panel; lift composition out without changing permissions.", [
    'value components/organizations/OrganizationSettingsPanel.tsx -> components/requests/ImportRequestsPanel.tsx',
  ]),
  ...withReason("Requests starts the existing background PDF workflow; expose a justified Jobs public operation.", [
    'value components/requests/LabRequestsGrid.tsx -> components/jobs/useGeneratePdfJob.ts',
  ]),
  ...withReason("Requests dashboard reads the existing Jobs contract; expose public data or compose in the shell.", [
    'value components/requests/OrganizationDashboardPanel.tsx -> services/organizationJobsApi.ts',
  ]),
  ...withReason("Document series reuses the exact version decoder from the requests API; extract the technical version contract.", [
    'value services/documentSeriesApi.ts -> services/labRequestsApi.ts',
  ]),
]

export const legacyCycles: Exception[] = [
  ...withReason('Language catalog parity imports the key type in reverse; colocate the key contract when migrating i18n.', [
    'type lib/uiText.en.ts -> lib/uiText.ts',
    'value lib/uiText.ts -> lib/uiText.en.ts',
  ]),
  ...withReason('Request pricing and API share a pricing DTO and exact-decimal validation; colocate the contract during the feature migration.', [
    'type components/requests/linePricing.ts -> services/labRequestsApi.ts',
    'value services/labRequestsApi.ts -> components/requests/linePricing.ts',
  ]),
]

// New public collaborations require an exact type/value edge and a reason.
export const publicCollaborations: Exception[] = []
