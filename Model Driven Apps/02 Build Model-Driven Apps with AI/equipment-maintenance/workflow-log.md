# Equipment Maintenance authoring workflow

## Phase 1 - Prerequisites and scope

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\check-version.js'`
No update message.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\resolve-interaction-mode.js'`
Interactive: true, attended.

`node --version`
v24.16.0.

`pac help`
Initial prerequisite check: PAC CLI Version 1.43.6; stopped for update.
User updated the CLI.

`pac help`
PAC CLI Version 2.16.1; prerequisite satisfied.

`pac auth list`
Active profile 1: Guanghui PROD. Profile 2: Guanghui Dev01.

`pac org who`
Confirmed Guanghui PROD at https://org5efadec2.crm.dynamics.com.
User explicitly requested this environment instead of development.
All environment operations so far are read-only.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\list-tables.js' --env 'https://org5efadec2.crm.dynamics.com' --search 'equipment,maintenancerequest,workorder,msdyn_customerasset,msdyn_workorder' --exact`
Found standard equipment and existing Dynamics 365 Customer Asset and Work Order tables.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\apps.js' list --env 'https://org5efadec2.crm.dynamics.com'`
37 existing apps, including Field Service. No Equipment Maintenance app listed.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\list-tables.js' --env 'https://org5efadec2.crm.dynamics.com' --type custom`
1934 custom tables; no prefix meets the documented dominant-prefix threshold.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\dataverse-request.js' 'https://org5efadec2.crm.dynamics.com' GET 'solutions?$select=uniquename,friendlyname&$expand=publisherid($select=customizationprefix)&$filter=ismanaged eq false and uniquename ne ''Default'' and uniquename ne ''Active'' and isvisible eq true&$top=10'`
Read succeeded; existing guanghui publisher available.

AskUserQuestion: App and data approach -> Create a new standalone Equipment Maintenance app with separate custom tables.
AskUserQuestion: Users and responsibilities -> Technicians view equipment and update assigned work orders. Managers maintain equipment, create and triage requests, assign work, and monitor overdue requests and work orders. Exclude inventory, purchasing, invoicing, and preventive maintenance scheduling.
AskUserQuestion: Solution for the app -> Create EquipmentMaintenance solution with existing guanghui publisher.
AskUserQuestion: Branding -> No answer; no custom theme will be authored.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\list-tables.js' --env 'https://org5efadec2.crm.dynamics.com' --search 'guanghui_equipment,guanghui_maintenancerequest,guanghui_workorder' --exact`
Read succeeded; all three proposed custom table names are available.

`New-Item -ItemType Directory -Path '.\equipment-maintenance' -Force | Select-Object -ExpandProperty FullName`
Created the local app working directory.

Persisted the confirmed personas and jobs. Data model, surfaces, access, and deployment plan are not yet approved. No Dataverse writes or deployment.

## Phase 1 - Data model approval

AskUserQuestion: Does this data model meet your needs? -> Approve the proposed data model; no changes.
Confirmed three custom tables, required primary names and work-order summary, status choices, due dates, optional source request, ownership-based technician assignment, original icon depictions, and Quick Find search columns.
Status updates are manual; completing a work order does not automatically resolve its source request.
Authored the approved schema and original SVG icons. Declared views and charts will use stable create identities so retries reuse the same row identity.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\lint-app-spec.js' --spec '@C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance\app-spec.json' --json`
Initial data-model lint found six required job-privilege arrays missing. Relayed all findings in chat. Added draft least-privilege grants for later access approval and reran the same command: no errors; remaining warnings concerned the not-yet-authored navigation, job surfaces, and overview page.

## Phase 1 - Screens and access approval

Authored record CRUD as native forms and views; the non-record overview is a generative page intent. No TSX generated before build approval.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\preview-app.js' --spec '@C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance\app-spec.json'`
Reproduced the entire rendered preview in chat.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\lint-app-spec.js' --spec '@C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance\app-spec.json' --json`
Full proposed spec: zero errors and zero warnings.

AskUserQuestion: Forms, views, charts, and overview -> Approve the preview with no sample data.
AskUserQuestion: Layout management -> Use standard adaptive layouts; no declared layout management.
AskUserQuestion: Security approval -> Approve the proposed roles without user/team assignments.

Displayed the role access table. Technicians read all equipment and requests, and read/update owned work orders. Managers create/read/update all app records and assign work orders; they can read system users for assignment. No delete/share grants. Explained that existing roles and sharing are additive. No users or teams will be assigned automatically.
Views and charts are declared so their columns, filters, sorting, and grouping follow the spec on rebuild. Existing-artifact adoption or overwrite requires separate approval. Stable create identities keep declared views/charts at the same IDs on retries.
Deployment approval remains outstanding. All Dataverse operations remain read-only.

## Phase 1 - Final deployment approval

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\build-model-app.js' --env 'https://org5efadec2.crm.dynamics.com' --spec '@C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance\app-spec.json' --verify --publish`
Read-only dry run succeeded: 70 steps, 35 creates, 35 not probed, zero already present. Reproduced the entire phase-grouped plan in chat and explained that not-probed steps are checked during the build.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\write-app-spec-doc.js' --spec '@C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance\app-spec.json' --env 'https://org5efadec2.crm.dynamics.com'`
Generated model-app-plan.md; no warnings. Linked the document in chat.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\dataverse-request.js' 'https://org5efadec2.crm.dynamics.com' GET RetrieveProvisionedLanguages`
Provisioned language: English (1033).

Plan-mode tools are unavailable in this host; used a structured final approval form after presenting the full engine plan instead.
AskUserQuestion: Final production deployment approval -> Approve: build, publish, and verify in Guanghui PROD.
Explicit approval covers data pre-build, live overview generation, full build, publication, and verification. No sample data and no role assignments. No destructive authority granted.

## Phase 1.5 - Data pre-build

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\build-model-app.js' --env 'https://org5efadec2.crm.dynamics.com' --spec '@C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance\app-spec.json' --stage data --apply`
First run created the solution and Equipment schema, then stopped on a lost response (ECONNRESET) creating Maintenance Request. Reported the interruption. Ran the same schema-only command again, in the same workspace: reused the created tables, completed all columns and relationships. Final result: 15 created, 20 skipped, zero failures.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\dataverse-request.js' 'https://org5efadec2.crm.dynamics.com' GET 'EntityDefinitions(LogicalName=''guanghui_workorder'')?$select=OwnershipType,EntitySetName'`
Confirmed OwnershipType UserOwned and entity set guanghui_workorders.

Read-only aggregate FetchXML test of olderthan-x-days value 0 on guanghui_maintenancerequest.guanghui_duedate returned HTTP 400, 0x80040203: The condition value should be greater than zero.
No sample rows were inserted. Do not deploy that invalid filter or substitute a different overdue threshold.
AskUserQuestion: Overdue reporting adjustment -> Approve: exact overdue reporting on Overview; native open-work views sorted by due date.
Renamed the two proposed overdue native views to Open Maintenance Requests and Open Maintenance Work Orders; removed the invalid date filter and kept unresolved-status filtering and ascending due-date sorting. The Overview still calculates the approved exact before-today overdue definition. User approved continuing deployment with this focused adjustment.

## Phase 1.5 - Overview generation and validation

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\genpage.js' types --env 'https://org5efadec2.crm.dynamics.com' --data-sources 'guanghui_equipment,guanghui_maintenancerequest,guanghui_workorder' --output-file 'C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance\RuntimeTypes.ts'`
Generated verified table types and Choice values.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\write-page-plan.js' --spec '@C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance\app-spec.json' --working-dir 'C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance' --env 'https://org5efadec2.crm.dynamics.com' --app 'Equipment Maintenance' --languages 'English (1033)'`
Generated app-builder-page-plan.md; dispatched one headless genpage-page-builder with Data mode dataverse, Connectors none, Telemetry disabled, and the verified RuntimeTypes.

Worker wrote maintenance-overview.tsx. Iteration check: Map/Set operations use Array.from; other for-of loops iterate arrays. Page includes manual retry, explicit errors, midnight rollover, pagination, and labelled incomplete counts at 100 pages per table.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\dataverse-request.js' 'https://org5efadec2.crm.dynamics.com' GET 'EntityDefinitions(LogicalName=''guanghui_workorder'')/Attributes(LogicalName=''ownerid'')/Microsoft.Dynamics.CRM.LookupAttributeMetadata?$select=LogicalName,AttributeType,Targets,IsValidForRead'`
Verified ownerid is readable, type Owner, targeting systemuser and team. The type generator omits this system lookup, so added the verified readonly _ownerid_value scalar to RuntimeTypes.ts and selected its formatted label for the overview. Regenerating RuntimeTypes.ts will require preserving this metadata-grounded addition.
Added work-order summaries and active-record filters so the overview matches the native views. No server-side writes were added by the page.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\check-griffel-styles.js' --file 'C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance\maintenance-overview.tsx'`
Passed after generation and again after the focused completion edits: no style or scroll-context problems.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\promote-intent-pages.js' --spec '@C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance\app-spec.json' --working-dir 'C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance'`
Transactional promotion succeeded for maintenance-overview.tsx.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\generate-page-manifest.js' 'C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance' 'equipment-maintenance'`
Generated the supported dependency manifest and genpage.d.ts for local type checking.

`npm install --ignore-scripts --no-audit --no-fund`
Installing the declared local validation dependencies. node_modules and the persistent build recovery workspace are excluded from Git.
Install completed successfully: 106 packages.

`npx --no-install tsc --noEmit --jsx react --target ES2020 --module commonjs --moduleResolution node --lib 'ES2021,DOM' --esModuleInterop --skipLibCheck --strict maintenance-overview.tsx RuntimeTypes.ts genpage.d.ts`
Strict TypeScript passed.
Executed the page's actual date and pagination functions in a Node/TypeScript validation harness. Passed: yesterday overdue; today/future/null not overdue; resolved/completed and cancelled excluded; DateOnly UTC calendar preserved; invalid dates rejected; continuations accumulated; missing continuation explicitly incomplete; read errors propagated rather than replaced with zero totals.

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\lint-app-spec.js' --spec '@C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance\app-spec.json' --json`
Final implemented spec: zero errors and zero warnings.

## Phase 2 - Full deployment

`node 'C:\Users\guazha\.copilot\installed-plugins\power-platform-skills\model-apps\scripts\build-model-app.js' --env 'https://org5efadec2.crm.dynamics.com' --spec '@C:\D\k_PowerPlatform\GH_PPKnowledgeSharing\Model Driven Apps\02 Build Model-Driven Apps with AI\equipment-maintenance\app-spec.json' --apply --verify --publish`
Started the full approved build in the same persistent workspace. No sample-data flag; no destructive flags.

Completed successfully: 35 created, 35 skipped, zero failures across 70 steps. Customizations published. Built-in read-only verification PASS: 107/107 present; no missing or unverified checks reported.

App ID: 70bfa449-9a91-43e3-9955-e97cd8dceb27
App URL: https://org5efadec2.crm.dynamics.com/main.aspx?appid=70bfa449-9a91-43e3-9955-e97cd8dceb27
Environment: Guanghui PROD.

Created all three forms, seven declared views, two work-order charts, the Maintenance Overview generative page, navigation, table icons, and both approved security roles. No sample records created; neither role assigned to any user or team. Existing Field Service app and tables remain separate.

## Phase 3 - Verification and handoff

Opened the app URL in the integrated browser. Microsoft sign-in is required, so actual page rendering, live data loading, and technician/manager user acceptance remain unverified. Did not enter credentials, bypass sign-in, create production test records, or assign users. An administrator must assign the appropriate role and validate access as a non-admin.

Regenerated model-app-plan.md against the deployed environment using write-app-spec-doc.js; no document warnings.
Keep the same .maker-workspace recovery and binding state for future builds.
