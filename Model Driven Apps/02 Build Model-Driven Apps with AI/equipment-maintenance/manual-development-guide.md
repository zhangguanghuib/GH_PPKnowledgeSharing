# Equipment Maintenance: step-by-step manual development guide

## 1. Purpose and build options

This guide explains how to build the Equipment Maintenance model-driven app using the Power Apps maker portal and Power Platform admin center, without running the app-builder skill or its deployment scripts.

It follows the approved [App Spec](./app-spec.json) and [design document](./model-app-plan.md).

**Important:** this app already exists in **Guanghui PROD**. Reading this guide does not change it.

Choose a path before starting:

| Your goal | Recommended path |
|---|---|
| Learn by rebuilding from scratch | Use a separate development environment with Dataverse. Follow all sections. |
| Manually maintain the existing app | Open the existing Equipment Maintenance solution. Inspect existing components instead of creating duplicates. Make and test changes in development before promotion. |
| Rebuild the exact React overview | Follow section 10A. Standard app components are manual; creating a new generative-page shell in the browser currently includes AI generation. Its code can then be edited manually. |
| Avoid AI completely | Build the standard app manually and use the custom-page alternative in section 10B. This is a different implementation, not a byte-for-byte recreation of the React overview. |

Do not rebuild inside production just for practice. A different solution name does not isolate tables with the same schema names in the same environment.

### What you will build

- Equipment register.
- Maintenance requests and request triage.
- Work orders assigned through the standard **Owner** field.
- Three main forms, including related-record subgrids.
- Seven public views and two work-order charts.
- Maintenance Overview landing page.
- Maintenance Technician and Maintenance Manager roles.

Inventory, purchasing, invoicing, preventive scheduling, automatic status transitions, and integrations are outside this app.

### Suggested learning sequence

1. Solution and tables.
2. Relationships and search.
3. Views and forms.
4. Charts and app navigation.
5. Overview.
6. Security, testing, and release.

Complete the checkpoint at the end of each section before continuing.

## 2. Prerequisites and environment safety

1. Open [Power Apps](https://make.powerapps.com).
2. Select your **development** environment in the environment picker.
3. Confirm that the environment has a Dataverse database.
4. Confirm that your maker account can customize tables and create model-driven apps. Security-role creation requires suitable administrator permissions.
5. Confirm that future users have appropriate Power Apps or Dynamics 365 licensing and environment access.
6. Use English labels for this reproduction.
7. Record the development environment name and URL so you can check them before publishing.

**Existing production reference**

- Environment: Guanghui PROD.
- Dataverse URL: `https://org5efadec2.crm.dynamics.com`.
- Solution unique name: `EquipmentMaintenance`.
- Publisher prefix: `guanghui`.
- App: [Equipment Maintenance](https://org5efadec2.crm.dynamics.com/main.aspx?appid=70bfa449-9a91-43e3-9955-e97cd8dceb27).

The original deployment passed 107 server-side checks. That does not replace browser testing or non-admin security testing.

**Checkpoint:** the maker portal clearly shows the intended development environment.

## 3. Create the solution and publisher

1. In Power Apps, select **Solutions**.
2. Select **New solution**.
3. Enter:

   | Setting | Value |
   |---|---|
   | Display name | Equipment Maintenance |
   | Name / unique name | EquipmentMaintenance |
   | Version | 1.0.0.0 for a new learning solution |
   | Publisher | Existing publisher with customization prefix `guanghui`, or a new training publisher |

4. If creating a publisher, set its customization prefix before creating tables.
5. Create and open the solution.
6. Create subsequent components from inside this solution.

Use `guanghui` if reproducing the provided source in a separate environment. If you choose another prefix, replace the corresponding schema references in the overview source and its types as well.

For the already-deployed production solution, **open it; do not create another solution to take over its components**.

**Checkpoint:** the solution exists and the publisher prefix is correct.

## 4. Create the three tables

### 4.1 General procedure

For each table:

1. Within the solution, select **New > Table** and use the full properties dialog if necessary.
2. Enter the display name, plural name, description, schema name, and primary column.
3. Choose **User or team** record ownership. This is essential for technician work-order access.
4. Save the table.
5. Open **Columns**, select **New column**, and add the columns below.
6. Check the generated logical name before saving. Avoid entering the publisher prefix twice when the designer adds it automatically.
7. Enter useful descriptions explaining what the data is used for.

Platform labels can move between releases; use the table's **Properties**, **Columns**, **Forms**, **Views**, and **Relationships** areas if the navigation differs.

**Naming rules**

- Schema names below are the intended names, including the prefix.
- Dataverse typically exposes their logical names in lowercase.
- The primary column is a human-readable name/number, not the table's GUID primary key.
- Use local, single-select Choices for the business statuses and priorities.
- Do not replace the built-in **Status** / **Status Reason** fields. The custom business lifecycle column is `guanghui_status`.
- Do not add a second custom Owner or Assigned Technician field. Use the built-in Owner.

### 4.2 Equipment

| Property | Value |
|---|---|
| Display name | Equipment |
| Plural name | Equipment |
| Schema name | guanghui_equipment |
| Primary column | Equipment Name |
| Primary column schema | guanghui_name |
| Primary column length | 150 |
| Primary column requirement | Business required |
| Purpose | Internal equipment register, separate from Field Service Customer Asset |

| Display name | Schema name | Maker data type | Required | Configuration |
|---|---|---|---|---|
| Asset Tag | guanghui_assettag | Single line of text | No | Internal identifier |
| Serial Number | guanghui_serialnumber | Single line of text | No | Manufacturer identifier |
| Location | guanghui_location | Single line of text | No | Physical location |
| Equipment Status | guanghui_status | Choice | Yes | Operational; Needs Maintenance; Out of Service |
| Notes | guanghui_notes | Multiple lines of text | No | Equipment context |

### 4.3 Maintenance Request

| Property | Value |
|---|---|
| Display name | Maintenance Request |
| Plural name | Maintenance Requests |
| Schema name | guanghui_maintenancerequest |
| Primary column | Request Title |
| Primary column schema | guanghui_name |
| Primary column length | 150 |
| Primary column requirement | Business required |
| Purpose | Reported equipment issue and its resolution |

| Display name | Schema name | Maker data type | Required | Configuration |
|---|---|---|---|---|
| Description | guanghui_description | Multiple lines of text | No | Symptoms and context |
| Priority | guanghui_priority | Choice | Yes | Low; Normal; High; Critical |
| Request Status | guanghui_status | Choice | Yes | New; Triaged; In Progress; Resolved; Cancelled |
| Due Date | guanghui_duedate | Date and time | No | Format **Date only** AND behavior **Date only** |
| Resolution Notes | guanghui_resolutionnotes | Multiple lines of text | No | How the issue was resolved |

### 4.4 Work Order

| Property | Value |
|---|---|
| Display name | Work Order |
| Plural name | Work Orders |
| Schema name | guanghui_workorder |
| Primary column | Work Order Number |
| Primary column schema | guanghui_name |
| Primary column length | 100 |
| Primary column requirement | Business required |
| Purpose | Technician work assigned through record ownership |

1. Create the table with the primary text column above.
2. Open that primary column and configure its supported **Autonumber** type/settings.
3. Use a string prefix of `WO-` and a five-digit sequence.
4. If the editor exposes the custom format, use `WO-{SEQNUM:5}`.
5. Review the preview and save. Autonumbers can contain gaps; do not treat them as gapless accounting sequences.

| Display name | Schema name | Maker data type | Required | Configuration |
|---|---|---|---|---|
| Summary | guanghui_summary | Single line of text | Yes | Maximum 200 characters |
| Priority | guanghui_priority | Choice | Yes | Low; Normal; High; Critical |
| Work Order Status | guanghui_status | Choice | Yes | Open; In Progress; On Hold; Completed; Cancelled |
| Due Date | guanghui_duedate | Date and time | No | Format **Date only** AND behavior **Date only** |
| Completion Date | guanghui_completiondate | Date and time | No | Format **Date only** AND behavior **Date only** |
| Work Performed | guanghui_workperformed | Multiple lines of text | No | Technician findings and work |

For text/memo lengths not explicitly specified above, the approved spec did not pin a length. Review the designer default and document any intentional choice.

### 4.5 Date and Choice checks

- A Date only display format alone does not guarantee Date only storage behavior. Set both when creating the three date columns.
- Do not change the behavior of an existing date column casually; existing data can be affected.
- Do not assume Choice numeric values from their order. A different publisher can generate different numbers.
- If reusing the React overview, compare its status/priority maps with the actual Choice values in your environment.
- Required Choices have no approved automatic default in this design. Select their values explicitly when entering data.

**Checkpoint:** three separate custom tables exist; Work Order uses user/team ownership and an autogenerated primary name.

## 5. Add relationships and configure search

### 5.1 Create lookup columns

Create these lookup columns on the **child** tables:

| Child table | Lookup label | Lookup schema name | Related parent table |
|---|---|---|---|
| Maintenance Request | Equipment | guanghui_EquipmentId | Equipment |
| Work Order | Equipment | guanghui_EquipmentId | Equipment |
| Work Order | Source Request | guanghui_MaintenanceRequestId | Maintenance Request |

For each lookup:

1. Open the child table, then **Columns > New column**.
2. Select **Lookup** and the parent table.
3. Enter its label and schema name.
4. Save. Dataverse creates the corresponding many-to-one/one-to-many relationship.
5. Inspect **Relationships** to confirm the direction.

Do not also create a second relationship for the same lookup. The Source Request lookup is optional; the approved spec does not mark the Equipment lookups required either.

Review relationship cascading before release. For a learning build, referential behavior with restricted parent deletion is a conservative choice; it is a recommendation, not a verified reproduction of every deployed cascade setting. Do not cascade delete maintenance history unintentionally.

Selecting Source Request does **not** automatically populate Equipment or validate that the equipment matches. Users select consistent values manually in this version.

### 5.2 Configure Quick Find

For each table:

1. Open **Views**.
2. Open its existing **Quick Find Active ...** view.
3. Find **Edit find table columns**, **Find columns**, or the equivalent search-column setting.
4. Set:

   | Table | Find columns |
   |---|---|
   | Equipment | Equipment Name, Asset Tag, Serial Number |
   | Maintenance Request | Request Title |
   | Work Order | Work Order Number, Summary |

5. Save and publish the view.

Find columns control what Quick Find matches; view columns control what results display. These are separate settings.

This does not by itself enable or configure environment-wide Dataverse search. That is a separate administrator decision.

**Checkpoint:** the three lookups exist, and Quick Find matches the intended fields.

## 6. Build the seven public views

### 6.1 Repeatable procedure

1. Open the table in the solution.
2. Select **Views > New view**.
3. Enter the exact name and a purpose-oriented description.
4. Add and order columns.
5. Configure filters and sorting.
6. Save and publish.

**All seven views include built-in Status = Active.** This is separate from Request Status or Work Order Status. A resolved request may remain an active Dataverse row and therefore still appear in its register.

Use **AND** between the conditions below. For an exclusion, use **Does not contain data** only when you really mean blank; it is not the same as **Does not equal**.

### 6.2 View definitions

| Table / view | Columns, left to right | Additional filters | Sort |
|---|---|---|---|
| Equipment / Equipment Register | Equipment Name, Asset Tag, Location, Equipment Status | None | Equipment Name ascending |
| Request / Maintenance Request Register | Request Title, Equipment, Priority, Request Status, Due Date | None | Created On descending |
| Request / Requests Awaiting Triage | Request Title, Equipment, Priority, Created On | Request Status = New | Created On ascending |
| Request / Open Maintenance Requests | Request Title, Equipment, Priority, Request Status, Due Date | Request Status != Resolved AND != Cancelled | Due Date ascending |
| Work Order / Maintenance Work Order Register | Work Order Number, Summary, Equipment, Owner, Work Order Status, Due Date | None | Due Date ascending |
| Work Order / My Open Work Orders | Work Order Number, Summary, Equipment, Priority, Work Order Status, Due Date | Owner = Current User AND Work Order Status != Completed AND != Cancelled | Due Date ascending |
| Work Order / Open Maintenance Work Orders | Work Order Number, Summary, Owner, Priority, Work Order Status, Due Date | Work Order Status != Completed AND != Cancelled | Due Date ascending |

Use the dynamic **Current User** condition, not your personal user name, for My Open Work Orders.

If the filter designer supports selecting multiple excluded Choice values, that can express the same two exclusions. Do not combine the two not-equal conditions with OR.

### 6.3 Open views are not overdue views

The deployed design deliberately uses open-record views sorted by due date. Exact overdue calculations are on the overview:

- Due date is strictly before the user's current calendar date.
- Null due dates are not overdue.
- Due today is not overdue.
- Resolved/completed and cancelled items are excluded.

Do not implement this as **Older than X days = 0**. Dataverse rejected that expression during this app's build. **Older than 1 day** is not an equivalent substitute.

**Checkpoint:** seven views exist, and My Open Work Orders uses a dynamic current-user filter.

## 7. Build the three main forms

### 7.1 General procedure

1. Open **Forms** for the table.
2. Create a **Main** form, or save a copy of the initial main form.
3. Give it the name below.
4. Add the table's business fields and lookups.
5. Use simple tabs and sections; the deployed spec used adaptive automatic layout rather than a fixed pixel layout.
6. Save and publish.

The layouts below are a clear manual equivalent, not a promise of identical generated field positions.

### 7.2 Equipment Details

Create a **General** tab:

- Equipment Name.
- Asset Tag.
- Serial Number.
- Location.
- Equipment Status.
- Notes.

Create a **Maintenance** tab with two subgrids:

| Subgrid label | Table | Related relationship | Default view |
|---|---|---|---|
| Maintenance Requests | Maintenance Request | Request's Equipment lookup | Maintenance Request Register |
| Work Orders | Work Order | Work Order's Equipment lookup | Maintenance Work Order Register |

For each subgrid, select **Show related records** / **Only related records**. Do not leave it showing every record in the table.

### 7.3 Maintenance Request Details

Create a **General** tab:

- Request Title.
- Equipment.
- Description.
- Priority.
- Request Status.
- Due Date.
- Resolution Notes.

Add a **Related Work Orders** subgrid:

- Table: Work Order.
- Related relationship: **Source Request**, not Equipment.
- Default view: Maintenance Work Order Register.
- Show related records only.

### 7.4 Work Order Details

Create a **General** tab:

- Work Order Number: read-only on the form.
- Summary.
- Equipment.
- Source Request.
- Owner.
- Priority.
- Work Order Status.
- Due Date.
- Completion Date.
- Work Performed.

Use the standard command bar **Assign** action for assignment.

The app does not automatically:

- Set Completion Date when status becomes Completed.
- Close a request when its work order is completed.
- Prevent a technician changing other editable fields on their own work order.

Form read-only settings are UX settings, not a security boundary. The approved technician role gives row-level Write access, not column-restricted Write access.

### 7.5 Set main-form order

1. In each table's form settings, place its new Details form first in the main-form order.
2. Include that form in the app.
3. Do not delete the platform's other forms just to make this form open.
4. Test with a user who has not previously selected a different form; remembered user preferences can affect the form initially opened.

**Checkpoint:** each parent form shows only its related children, and the work-order number cannot be edited on the form.

## 8. Create the two work-order charts

1. Open the Work Order table's **Charts** area.
2. If the modern designer does not expose chart authoring, open the supported classic solution/chart designer from the available menu.
3. Create public/system charts, not personal charts:

   | Chart name | Type | Series / measure | Category |
   |---|---|---|---|
   | Maintenance Work Orders by Priority | Pie | Count of Work Order records | Priority |
   | Maintenance Work Orders by Status | Column | Count of Work Order records | Work Order Status |

4. Use Count, not Sum, on the record identifier or another always-populated field.
5. Save, close, and publish.

Charts generally reflect the selected view and the signed-in user's accessible records. They are not automatically organization-wide or overdue-only.

**Checkpoint:** both charts can be selected from a Work Order grid.

## 9. Assemble the model-driven app

1. In the solution, select **New > App > Model-driven app**.
2. Name it **Equipment Maintenance**.
3. Set the description to: "Track equipment, triage maintenance requests, and assign and complete maintenance work."
4. Use the modern app experience where available. Do not change environment-wide appearance settings to reproduce it.
5. Add table pages for:
   - Equipment.
   - Maintenance Request.
   - Work Order.
6. In the app designer's table assets/settings, include the three Details forms, seven views, and two charts created earlier.
7. Arrange navigation:

   ```text
   Maintenance
     Overview
       Maintenance Overview       [add in section 10]
     Maintenance Records
       Equipment
       Maintenance Requests
       Work Orders
   ```

8. Place the Overview entry first when it exists.
9. Save. Publish only after checking the selected environment.

### Optional matching icons

The original app uses three SVG icons: equipment cabinet with wrench, alert document, and clipboard with checkmark.

To reproduce them:

1. Copy the corresponding SVG `content` from the `webResources` entries in [app-spec.json](./app-spec.json) into individual `.svg` files.
2. In the solution, create SVG web resources with the matching names:
   - `guanghui_equipment_icon`.
   - `guanghui_maintenancerequest_icon`.
   - `guanghui_workorder_icon`.
3. Publish those web resources.
4. Set each table's vector icon to its corresponding resource using table properties or the available classic icon-setting dialog.
5. Let table navigation use the table icon.

Do not paste the JSON string wrapper into an SVG file. Icons are optional for function, but help match the deployed app.

**Checkpoint:** the app opens with all three tables, forms, views, and charts.

## 10. Implement Maintenance Overview

### 10.1 Required behavior for either implementation

The overview reads the signed-in user's accessible, active Dataverse records.

| Metric | Definition |
|---|---|
| Equipment needing attention | Equipment Status = Needs Maintenance or Out of Service |
| Open requests | Request Status is neither Resolved nor Cancelled |
| Overdue requests | Open request AND nonblank Due Date before today's local calendar date |
| Open work orders | Work Order Status is neither Completed nor Cancelled |
| Overdue work orders | Open work order AND nonblank Due Date before today's local calendar date |

Include actionable lists with record name, equipment, priority, business status, and due date. Show the work-order Owner. Open native record forms for updates.

Required states:

- Loading.
- Genuine empty result.
- Read error with retry.
- Manual refresh.
- Incomplete result explicitly identified as incomplete.

Label counts as **accessible records**, not company-wide totals. Never display zero as a substitute for a failed read.

### 10A. Match the deployed React generative page

**Existing app**

1. Edit Equipment Maintenance in the app designer.
2. Open **Maintenance Overview**.
3. Open its **Code** tab and select **Edit**.
4. Inspect the code and data sources before changing anything.
5. Save a code backup before editing.
6. Make a small change, save the iteration, and preview.
7. Publish the page, then save/publish the app if its navigation or membership changed.

Do not run an old local app-builder deployment after making portal edits without reconciling those edits into the local source; otherwise a later rebuild can replace your page changes.

**New app in a separate environment**

1. In the app designer, select **Add page > Generative page > Describe a page**.
2. Add the three custom Dataverse tables as data sources.
3. Use the overview requirements in section 10.1 as the initial page description.
4. Generate the initial page shell, then open **Code > Edit**.
5. Use [maintenance-overview.tsx](./maintenance-overview.tsx) as the implementation reference.
6. Check the page editor's generated types and data API contract against [RuntimeTypes.ts](./RuntimeTypes.ts).
7. Match the actual table/column logical names and Choice numeric values.
8. Save, preview, correct errors, and publish.
9. Add the page to the Overview navigation group.

**This initial shell-generation step uses AI.** The documented browser creation flow is not an entirely AI-free blank React-page creator. The rest of the app does not require this step, and existing generative-page code can be maintained manually.

The in-browser experience also has region/tenant availability requirements. If **Generative page** is absent, do not assume the deployed app is broken; check availability or use section 10B.

**Source adaptation checklist**

- The local source imports types from `./RuntimeTypes`. Do not assume that uploading or pasting one `.tsx` file uploads that neighboring file. Use the editor's supported generated type surface and resolve its compiler errors before publishing.
- `_ownerid_value` is the readable Owner lookup value; its formatted annotation provides a display name. The local type file contains a metadata-verified owner addition that a fresh generator may omit.
- The deployed code's terminal-status numbers are `100000003` and `100000004`. Verify them in your target; do not blindly reuse these numbers with a different publisher.
- Query all result pages. The reference page uses 500-row pages and a 100-page safety cap, showing lower-bound counts if incomplete.
- Preserve Date only calendar components; do not convert due dates through local timestamp shifts.
- Compare overdue dates against the current local calendar day, and refresh that boundary at midnight.
- Navigate using the supported model-driven navigation API, not a hardcoded production URL.
- Keep the page scrollable inside the fixed-height app host.
- Check errors in the browser as well as successful compilation.

The reference source is not a standalone React website or an HTML web resource. It expects the generative-page runtime and its `dataApi`.

### 10B. Entirely manual low-code alternative: a custom page

This option avoids generating React code. It gives you an equivalent operational landing surface, but it does not automatically reproduce the exact React layout or its pagination/count implementation.

1. In the model-driven app designer, select **Add page > Custom page**, then create a new page. Alternatively create the custom page within the solution and add it to the app.
2. Open it in the canvas/custom-page designer.
3. Add the three Dataverse tables as data sources.
4. Create a responsive vertical layout with a header, Refresh action, metric area, and scrollable record-list sections.
5. Add an Equipment gallery filtered to active equipment whose Equipment Status is Needs Maintenance or Out of Service.
6. Add a Requests gallery filtered to active requests excluding Resolved and Cancelled. Apply the additional nonblank due-date/before-today conditions for its overdue section.
7. Add a Work Orders gallery filtered to active work orders excluding Completed and Cancelled. Apply the same due-date conditions for overdue work.
8. Bind labels to record name, equipment lookup name, priority, status, due date, and work-order owner where applicable.
9. Sort request and work-order queues by Due Date ascending.
10. Use the custom page's supported record-navigation behavior to open the selected Dataverse record in its native model-driven form.
11. Add explicit loading/error handling and a Refresh action that refreshes all three data sources.
12. Save and publish the custom page, then add it to the app navigation and publish the app.

**Important correctness work before adding exact KPI totals**

- Use the formula editor's actual table and Choice names; they differ from React's logical-name strings.
- Ensure filtering stays delegated to Dataverse. Do not load the tables into local collections and assume you have all records.
- `CountRows` can use a cached Dataverse count; filtered delegated counts have documented limits and can require enhanced delegation settings.
- Raising the canvas data row limit to 2,000 does not make a nondelegable count complete.
- Before labeling any metric an exact total, validate its delegation and documented count limits with a dataset beyond the client row limit.
- If you have not implemented trustworthy totals, label the page as a queue/list overview and omit numeric KPI cards rather than showing misleading values. That is a deliberate reduced-scope alternative, not full parity with section 10A.

For full React parity, prefer 10A. For a fully manual low-code page, finish and test this custom-page implementation before releasing it as an equivalent.

**Checkpoint:** the chosen overview works with real accessible data, handles failures, and does not silently truncate totals.

## 11. Create security roles and grant app access

### 11.1 Create each role with baseline app privileges

1. Open [Power Platform admin center](https://admin.powerplatform.microsoft.com).
2. Go to **Manage > Environments > your development environment > Settings > Users + permissions > Security roles**.
3. Create **Maintenance Technician**.
4. Keep **Include App Opener privileges for running Model-Driven apps** enabled, where offered.
5. Create **Maintenance Manager** in the same way.
6. If the UI does not offer that switch, use the supported App Opener baseline approach documented by Microsoft.
7. Do not copy System Administrator to create an end-user role.

The matrices below describe the **business-table permissions**. They are not a complete list of platform privileges needed to render grids, save UI settings, and open the app.

### 11.2 Maintenance Technician permissions

| Table | Create | Read | Write | Delete | Append | Append To | Assign | Share |
|---|---|---|---|---|---|---|---|---|
| Equipment | None | Organization | None | None | None | None | None | None |
| Maintenance Request | None | Organization | None | None | None | None | None | None |
| Work Order | None | User | User | None | None | None | None | None |

Technicians can update work orders they own, subject to all effective access. They cannot create orders or change the equipment/request relationships with this role alone.

### 11.3 Maintenance Manager permissions

| Table | Create | Read | Write | Delete | Append | Append To | Assign | Share |
|---|---|---|---|---|---|---|---|---|
| Equipment | Organization | Organization | Organization | None | None | Organization | None | None |
| Maintenance Request | Organization | Organization | Organization | None | Organization | Organization | None | None |
| Work Order | Organization | Organization | Organization | None | Organization | None | Organization | None |
| User / systemuser | None | Organization | None | None | None | None | None | None |

Append is needed on a child record; Append To is needed on its lookup target. Do not grant unrelated delete/share permissions to resolve a lookup error.

### 11.4 Associate the roles with the app

1. In Power Apps, find Equipment Maintenance in **Apps**.
2. Select **Share** / **Manage roles**, as exposed by your app-management UI.
3. Enable app access for Maintenance Technician and Maintenance Manager.
4. Save.
5. If forms have role restrictions, ensure the intended roles can use their forms. The approved app did not require persona-specific form restrictions.
6. Ensure custom roles are included in the solution for deployment; add existing security roles if they were created outside the solution.

App access and data access are different. Granting access to the app does not grant access to its tables.

### 11.5 Assign users only when ready

The deployed app deliberately has **no automatic user or team role assignments**.

For development testing, an administrator can assign the roles to designated test users after approval. In production, assign them through your normal access process.

Permissions are additive across all roles, ownership, teams, sharing, and other security mechanisms. Do not use an administrator account to prove technician restrictions.

**Checkpoint:** both roles exist, have the intended business permissions and app baseline, and are associated with the app.

## 12. Test the complete workflow

Use synthetic test records only in development. This guide does not authorize creating test records or assigning users in production.

### 12.1 Prepare a small test dataset

Using a manager test account:

1. Create Equipment: `TRAINING - Pump A`, status Needs Maintenance.
2. Create a request linked to Pump A, priority High, status New, due yesterday.
3. Create a work order linked to the equipment and request, status Open, due yesterday.
4. Assign the work order to Technician A using **Assign**.
5. Create a second order assigned to Technician B, if a second test user is available.
6. Create additional date-boundary cases from the test table below.

Manually select required statuses and priorities. Do not assume defaults.

### 12.2 Acceptance tests

| Test | Expected result |
|---|---|
| Create equipment, request, order | Records save and relationships resolve correctly |
| Create work order | Work Order Number is generated and displayed read-only |
| Open Equipment Details | Only that equipment's related requests/orders appear |
| Open Request Details | Only orders linked through Source Request appear |
| Search by asset tag or serial number | Equipment is found through Quick Find |
| Search work order by summary | Work order is found through Quick Find |
| My Open Work Orders as Technician A | Own unfinished orders appear; another technician's order does not appear merely because it exists |
| Update own work order as Technician A | Status and Work Performed save |
| Attempt manager actions as Technician A | No create/assign/delete access from the technician role alone |
| Inspect technician effective access | Other roles/team access have not accidentally broadened the test |
| Manager opens all work orders | All organization-accessible work appears |
| Due yesterday + open | Included in overdue |
| Due today or tomorrow + open | Not included in overdue |
| Blank due date | Not included in overdue |
| Completed/resolved/cancelled + past due | Not included in overdue |
| Business status completed, built-in Status active | Register may still show the row; open queue excludes it |
| Complete work order | Request remains unchanged until manager updates it |
| Overview with no records | Genuine empty state, not an error |
| Overview read failure | Error and retry, not fake zero totals |
| Overview with multiple data pages | All pages read, or explicit incomplete/lower-bound totals |
| Narrow browser and long queues | Content remains usable and scrollable |
| Refresh after a record update | Cards and lists reflect current data |
| Next calendar day / different timezone | Date only values do not shift; overdue boundary updates correctly |

If the overview lists an Owner but displays "Name unavailable," inspect readable owner metadata, formatted values, and platform User read access instead of hardcoding user names.

**Checkpoint:** manager and technician tests pass as non-admin users; date and pagination tests pass.

## 13. Publish, package, and release

### New learning app

1. Save and publish the components you changed.
2. Save and publish the model-driven app.
3. Reopen it from the Apps list and verify the published version.
4. Complete section 12 before calling it ready.

### Team development and production

1. Keep the development solution unmanaged.
2. Confirm that tables, columns, relationships, forms, views, charts, web resources, app, page, and security roles are included.
3. Run Solution Checker and resolve relevant findings.
4. Increment the solution version.
5. Export a backup and your organization's approved deployment package; managed solutions are generally preferred for downstream managed application lifecycle management.
6. Import into a test environment, review dependencies, publish as required, and rerun acceptance tests.
7. Promote to production only through an approved release process.
8. Assign production roles to approved users separately.

**Existing Guanghui PROD caution:** EquipmentMaintenance is already an unmanaged deployment. Do not assume you can import a same-name managed package over it. Have your administrator design the migration/layering strategy before attempting that conversion. For learning, use separate development/test environments instead.

Publishing a table or app can publish other pending customizations on that component. Coordinate with other makers; avoid **Publish all customizations** in a shared production environment without reviewing its scope.

Solution exports normally move definitions, not your equipment/request/order business data. Role definitions move, but user access assignments must be planned separately.

## 14. Troubleshooting

| Symptom | Check |
|---|---|
| Duplicate table/schema-name error | You may be in the existing production environment. Reuse the intended component or switch to development; do not delete the production table. |
| Technician sees too many orders | Other roles, teams, shares, ownership, and actual Read scope |
| Technician sees no orders | Owner, effective role assignment, active state, business status, and current-user view filter |
| User can open app but not its grid | Table Read plus App Opener/platform privileges |
| Manager cannot select equipment/request | Parent Read/Append To and child Append privileges |
| Manager cannot assign an order | Work Order Assign privilege, target user's environment access, and User read privileges |
| Subgrid shows every record | Related-record filter or the chosen relationship is wrong |
| Due dates shift one day | Column uses User local behavior or page converts Date only values through local time |
| Overview numbers are too small | Missing pagination, nondelegable formulas, or count limits |
| Open view includes due-today items | Expected: an open queue is not an overdue-only queue |
| Completion does not close request | Expected: no automatic cross-record transition exists |
| Old form still opens | App form membership, form order, published state, and remembered user form |
| Generative page option missing | Region/tenant availability or permissions; consider a custom page |
| Portal code cannot resolve RuntimeTypes | Local source import is not automatically a browser-editor module; adapt to the editor's supported generated types |
| A later automated rebuild replaces a portal edit | Local source/spec was not reconciled with manual changes |

## 15. Reference files and official documentation

### Files for this app

- [App Spec](./app-spec.json): authoritative field, view, chart, role, and navigation definitions.
- [Generated design document](./model-app-plan.md): concise functional specification.
- [Overview React source](./maintenance-overview.tsx): implemented page behavior.
- [Runtime types](./RuntimeTypes.ts): verified schema/type reference for the original environment.
- [Workflow log](./workflow-log.md): original deployment decisions and verification.

Do not hand-edit the generated design document to change the app. Make the intended component changes and keep the App Spec/source aligned if you plan to use automated builds later.

### Official Microsoft references

- [Create and edit tables](https://learn.microsoft.com/power-apps/maker/data-platform/create-edit-entities-portal).
- [Autonumber columns](https://learn.microsoft.com/power-apps/maker/data-platform/autonumber-fields).
- [Date and time column behavior](https://learn.microsoft.com/power-apps/maker/data-platform/behavior-format-date-time-field).
- [Create and edit views](https://learn.microsoft.com/power-apps/maker/model-driven-apps/create-edit-views).
- [Create and design forms](https://learn.microsoft.com/power-apps/maker/model-driven-apps/create-design-forms).
- [Generative pages and manual code editing](https://learn.microsoft.com/power-apps/maker/model-driven-apps/generative-pages).
- [Custom pages overview](https://learn.microsoft.com/power-apps/maker/model-driven-apps/model-app-page-overview).
- [Power Fx count functions and delegation limits](https://learn.microsoft.com/power-platform/power-fx/reference/function-table-counts).
- [Create and edit security roles, including App Opener baseline](https://learn.microsoft.com/power-platform/admin/create-edit-security-role).
- [Security-role privileges](https://learn.microsoft.com/power-platform/admin/security-roles-privileges).

Portal labels and feature availability change over time. Follow the documented supported designer for your environment rather than attempting unsupported direct metadata edits.
