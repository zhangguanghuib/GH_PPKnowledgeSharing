# Equipment Maintenance — design

Track equipment, triage maintenance requests, and assign and complete maintenance work.

**Routing description:** For maintenance managers and technicians managing internal equipment maintenance requests and assigned work. Separate from Dynamics 365 Field Service; excludes inventory, purchasing, invoicing, and preventive maintenance scheduling.

Generated from `app-spec.json` by `scripts/write-app-spec-doc.js`. **Regenerate rather than
hand-edit** — `app-spec.json` is the source of truth, so a manual edit here is lost on the next
run and silently disagrees with what actually builds.

## Environment

| Setting | Value |
|---|---|
| Environment | https://org5efadec2.crm.dynamics.com |
| Solution | EquipmentMaintenance |
| Publisher prefix | guanghui |

## Jobs to be done

| Persona | Job to be done | Surfaces that satisfy it |
|---|---|---|
| Maintenance Technician | View equipment — Read equipment details needed to carry out assigned maintenance. | Equipment Register, Equipment Details |
| Maintenance Technician | Complete assigned work orders — Find assigned work and record progress, completion details, and work performed. | My Open Work Orders, Work Order Details, Maintenance Request Details, maintenance-overview |
| Maintenance Manager | Maintain equipment — Maintain the equipment register used to identify assets requiring maintenance. | Equipment Register, Equipment Details |
| Maintenance Manager | Triage maintenance requests — Record equipment issues, assess urgency, and track their resolution. | Maintenance Request Register, Requests Awaiting Triage, Maintenance Request Details |
| Maintenance Manager | Assign work — Create work orders, select the responsible technician, and set due dates. | Maintenance Work Order Register, Work Order Details |
| Maintenance Manager | Monitor overdue maintenance — Review outstanding requests and work orders to identify overdue work and act on it. | Open Maintenance Requests, Open Maintenance Work Orders, maintenance-overview |

**Deliberately out of scope**

- Maintenance Technician — Inventory
- Maintenance Technician — Purchasing
- Maintenance Technician — Invoicing
- Maintenance Technician — Preventive maintenance scheduling
- Maintenance Manager — Inventory
- Maintenance Manager — Purchasing
- Maintenance Manager — Invoicing
- Maintenance Manager — Preventive maintenance scheduling

## Data model

### Equipment `guanghui_equipment`

Internal equipment register used to identify assets requiring maintenance, separate from Field Service customer assets.

**Nav icon:** an equipment cabinet with a small wrench

| Column | Type | Notes |
|---|---|---|
| Equipment Name | Text | primary name |
| Asset Tag | Text | — |
| Serial Number | Text | — |
| Location | Text | — |
| Equipment Status | Choice | required; choices: Operational, Needs Maintenance, Out of Service |
| Notes | Memo | — |

### Maintenance Request `guanghui_maintenancerequest`

An equipment issue recorded and triaged by a maintenance manager, with its own resolution status.

**Nav icon:** a document with an alert mark

| Column | Type | Notes |
|---|---|---|
| Request Title | Text | primary name |
| Description | Memo | — |
| Priority | Choice | required; choices: Low, Normal, High, Critical |
| Request Status | Choice | required; choices: New, Triaged, In Progress, Resolved, Cancelled |
| Due Date | DateTime | — |
| Resolution Notes | Memo | — |

### Work Order `guanghui_workorder`

Maintenance work assigned through record ownership to a technician, separate from Dynamics 365 Field Service work orders.

**Nav icon:** a clipboard with a checkmark

| Column | Type | Notes |
|---|---|---|
| Work Order Number | Text | primary name, auto-number `WO-{SEQNUM:5}` |
| Summary | Text | required |
| Priority | Choice | required; choices: Low, Normal, High, Critical |
| Work Order Status | Choice | required; choices: Open, In Progress, On Hold, Completed, Cancelled |
| Due Date | DateTime | — |
| Completion Date | DateTime | — |
| Work Performed | Memo | — |

### Relationships

| Kind | From | To | Lookup | Label |
|---|---|---|---|---|
| 1:N | guanghui_equipment | guanghui_maintenancerequest | guanghui_EquipmentId | Equipment |
| 1:N | guanghui_equipment | guanghui_workorder | guanghui_EquipmentId | Equipment |
| 1:N | guanghui_maintenancerequest | guanghui_workorder | guanghui_MaintenanceRequestId | Source Request |

## Surfaces

### Generative pages

| Page | Key | Purpose | Reads | Navigates to | State |
|---|---|---|---|---|---|
| Maintenance Overview | `maintenance-overview` | Read-only maintenance landing page using live Dataverse data and the signed-in user's existing access. Show equipment needing maintenance or out of service, open request count, overdue request count, open work order count, and overdue work order count. Show actionable lists of overdue requests and work orders with equipment, priority, status, due date, and work-order owner. An item is overdue only when its DateOnly due date is before the user's current calendar date and its status is not Resolved/Cancelled for requests or Completed/Cancelled for work orders. Null due dates are not overdue. Technicians see only work orders their effective Dataverse access allows; label these counts as accessible work, not organization-wide totals. Use verified column metadata and choice values from RuntimeTypes; never guess option numbers. Resolve owner display names using formatted values, and navigate to native model-driven record forms for updates and the standard Assign action. Provide refresh, loading, genuine empty states, and explicit error/retry states. Do not mask failures with zero totals. Implement paginated/aggregate queries so counts and lists are not silently truncated; distinguish incomplete totals if any query limit is reached. Use standard Fluent UI styling without custom brand colors. No mock data, connectors, telemetry, custom approval process, or classic dashboard. | guanghui_equipment, guanghui_maintenancerequest, guanghui_workorder | — | built (`maintenance-overview.tsx`) |

### Forms

| Form | Table | Type | Layout | Sub-grids |
|---|---|---|---|---|
| Equipment Details | guanghui_equipment | Main | auto | guanghui_maintenancerequest, guanghui_workorder |
| Maintenance Request Details | guanghui_maintenancerequest | Main | auto | guanghui_workorder |
| Work Order Details | guanghui_workorder | Main | auto | — |

### Views

| View | Table | Columns | Filters | Sort |
|---|---|---|---|---|
| Equipment Register | guanghui_equipment | guanghui_name, guanghui_assettag, guanghui_location, guanghui_status | — | guanghui_name asc |
| Maintenance Request Register | guanghui_maintenancerequest | guanghui_name, guanghui_equipmentid, guanghui_priority, guanghui_status, guanghui_duedate | — | createdon desc |
| Requests Awaiting Triage | guanghui_maintenancerequest | guanghui_name, guanghui_equipmentid, guanghui_priority, createdon | guanghui_status eq New | createdon asc |
| Open Maintenance Requests | guanghui_maintenancerequest | guanghui_name, guanghui_equipmentid, guanghui_priority, guanghui_status, guanghui_duedate | guanghui_status not-in Resolved/Cancelled | guanghui_duedate asc |
| Maintenance Work Order Register | guanghui_workorder | guanghui_name, guanghui_summary, guanghui_equipmentid, ownerid, guanghui_status, guanghui_duedate | — | guanghui_duedate asc |
| My Open Work Orders | guanghui_workorder | guanghui_name, guanghui_summary, guanghui_equipmentid, guanghui_priority, guanghui_status, guanghui_duedate | ownerid eq-userid; guanghui_status not-in Completed/Cancelled | guanghui_duedate asc |
| Open Maintenance Work Orders | guanghui_workorder | guanghui_name, guanghui_summary, ownerid, guanghui_priority, guanghui_status, guanghui_duedate | guanghui_status not-in Completed/Cancelled | guanghui_duedate asc |

### Charts

| Chart | Table | Type | Measure | Grouped by |
|---|---|---|---|---|
| Maintenance Work Orders by Priority | guanghui_workorder | Pie | count | guanghui_priority |
| Maintenance Work Orders by Status | guanghui_workorder | Column | count | guanghui_status |

## Navigation

- **Maintenance**
  - Overview
    - Maintenance Overview → page `maintenance-overview`
  - Maintenance Records
    - Equipment → table `guanghui_equipment` — icon: the table's own
    - Maintenance Requests → table `guanghui_maintenancerequest` — icon: the table's own
    - Work Orders → table `guanghui_workorder` — icon: the table's own

## Security

### Role: Maintenance Technician

The app is granted to this role, so it opens for this persona.

| Table | Access | Scope |
|---|---|---|
| guanghui_equipment | read | organization |
| guanghui_workorder | read, write | user |
| guanghui_maintenancerequest | read | organization |

### Role: Maintenance Manager

The app is granted to this role, so it opens for this persona.

| Table | Access | Scope |
|---|---|---|
| guanghui_equipment | create, read, write, appendTo | organization |
| guanghui_maintenancerequest | create, read, write, append, appendTo | organization |
| guanghui_workorder | create, read, write, append, assign | organization |
| systemuser | read | organization |

### Access to the app

The app `guanghui_equipmentmaintenance` already exists in https://org5efadec2.crm.dynamics.com and these roles are associated with it, so their users can open it:

| Role | In this spec |
|---|---|
| Maintenance Manager | may be the role of persona `Maintenance Manager` (matched by name); if it is, a build keeps this association |
| Maintenance Technician | may be the role of persona `Maintenance Technician` (matched by name); if it is, a build keeps this association |
| System Administrator | not touched by this spec |
| System Customizer | not touched by this spec |

A build with this spec associates the app with the roles of personas `Maintenance Technician` and `Maintenance Manager`, and leaves every other association as it is. Opening the app is one thing and using a table another: the privileges on the tables this spec introduces are declared separately, below.
