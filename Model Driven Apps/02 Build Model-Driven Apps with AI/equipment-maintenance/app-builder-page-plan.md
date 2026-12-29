# Genpage Plan

## User Requirements
Track equipment, triage maintenance requests, and assign and complete maintenance work.

## Working Directory
C:/D/k_PowerPlatform/GH_PPKnowledgeSharing/Model Driven Apps/02 Build Model-Driven Apps with AI/equipment-maintenance

## Plugin Root
C:/Users/guazha/.copilot/installed-plugins/power-platform-skills/model-apps

## Environment
- URL: https://org5efadec2.crm.dynamics.com
- App: Equipment Maintenance
- Languages: English (1033)
- Solution: EquipmentMaintenance
- Publisher Prefix: guanghui
- Mode: app-builder

## Pages
| Page | Key | File | Purpose | Entities |
|------|-----|------|---------|----------|
| Maintenance Overview | maintenance-overview | maintenance-overview.tsx | Read-only maintenance landing page using live Dataverse data and the signed-in user's existing access. Show equipment needing maintenance or out of service, open request count, overdue request count, open work order count, and overdue work order count. Show actionable lists of overdue requests and work orders with equipment, priority, status, due date, and work-order owner. An item is overdue only when its DateOnly due date is before the user's current calendar date and its status is not Resolved/Cancelled for requests or Completed/Cancelled for work orders. Null due dates are not overdue. Technicians see only work orders their effective Dataverse access allows; label these counts as accessible work, not organization-wide totals. Use verified column metadata and choice values from RuntimeTypes; never guess option numbers. Resolve owner display names using formatted values, and navigate to native model-driven record forms for updates and the standard Assign action. Provide refresh, loading, genuine empty states, and explicit error/retry states. Do not mask failures with zero totals. Implement paginated/aggregate queries so counts and lists are not silently truncated; distinguish incomplete totals if any query limit is reached. Use standard Fluent UI styling without custom brand colors. No mock data, connectors, telemetry, custom approval process, or classic dashboard. | guanghui_equipment, guanghui_maintenancerequest, guanghui_workorder |

## Entity Creation Required
No entity creation required — all entities already exist.

## Existing Entities
guanghui_equipment, guanghui_maintenancerequest, guanghui_workorder

## Connector Bindings
No connector bindings.

## Custom API Bindings
No custom API bindings.

## Design Preferences
- Styling: Fluent UI V9 defaults; clean, content-first layout
- Features: Search, sorting and filtering where the page lists records
- Accessibility: WCAG AA (ARIA labels, keyboard navigation, semantic HTML)

## Relevant Samples
| Page | Sample | Reason |
|------|--------|--------|
| Maintenance Overview | 9-list-with-caching.tsx | Dataverse-bound page: queryTable + DataTable rows with the on-mount de-dupe cache |

## Per-Page Specifications

### Maintenance Overview
- **Key:** maintenance-overview
- **File:** maintenance-overview.tsx
- **Purpose:** Read-only maintenance landing page using live Dataverse data and the signed-in user's existing access. Show equipment needing maintenance or out of service, open request count, overdue request count, open work order count, and overdue work order count. Show actionable lists of overdue requests and work orders with equipment, priority, status, due date, and work-order owner. An item is overdue only when its DateOnly due date is before the user's current calendar date and its status is not Resolved/Cancelled for requests or Completed/Cancelled for work orders. Null due dates are not overdue. Technicians see only work orders their effective Dataverse access allows; label these counts as accessible work, not organization-wide totals. Use verified column metadata and choice values from RuntimeTypes; never guess option numbers. Resolve owner display names using formatted values, and navigate to native model-driven record forms for updates and the standard Assign action. Provide refresh, loading, genuine empty states, and explicit error/retry states. Do not mask failures with zero totals. Implement paginated/aggregate queries so counts and lists are not silently truncated; distinguish incomplete totals if any query limit is reached. Use standard Fluent UI styling without custom brand colors. No mock data, connectors, telemetry, custom approval process, or classic dashboard.
- **Entities:** guanghui_equipment, guanghui_maintenancerequest, guanghui_workorder
- **Needs caching:** true
- **Key Features:** Read-only maintenance landing page using live Dataverse data and the signed-in user's existing access. Show equipment needing maintenance or out of service, open request count, overdue request count, open work order count, and overdue work order count. Show actionable lists of overdue requests and work orders with equipment, priority, status, due date, and work-order owner. An item is overdue only when its DateOnly due date is before the user's current calendar date and its status is not Resolved/Cancelled for requests or Completed/Cancelled for work orders. Null due dates are not overdue. Technicians see only work orders their effective Dataverse access allows; label these counts as accessible work, not organization-wide totals. Use verified column metadata and choice values from RuntimeTypes; never guess option numbers. Resolve owner display names using formatted values, and navigate to native model-driven record forms for updates and the standard Assign action. Provide refresh, loading, genuine empty states, and explicit error/retry states. Do not mask failures with zero totals. Implement paginated/aggregate queries so counts and lists are not silently truncated; distinguish incomplete totals if any query limit is reached. Use standard Fluent UI styling without custom brand colors. No mock data, connectors, telemetry, custom approval process, or classic dashboard.
- **Components:** Fluent UI V9 (unsized Regular/Filled icons only)
- **Layout:** Responsive flexbox/grid with relative units (never 100vh/100vw)
- **Data Binding:** dataApi.queryTable / retrieveRow over the entities above
- **Interactions:** In-page interactions only (no cross-page navigation)
