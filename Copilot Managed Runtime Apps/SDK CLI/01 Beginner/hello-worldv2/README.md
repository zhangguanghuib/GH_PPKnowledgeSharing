# People / Atlas

A React + TypeScript organization explorer for Copilot Managed Runtime, using live Microsoft Entra reporting relationships through the Office 365 Users connector.

## Source control and deployment

This app is tracked as a normal folder in the `GH_PPKnowledgeSharing` GitHub repository, not as a submodule. Its existing live deployment and platform-managed Git repository remain separate and unchanged.

To deploy future updates, clone the existing app into a separate directory using `ms app clone`, copy the updated source files into that clone (excluding `.git`, `node_modules`, and `dist`), then commit, push, and run `ms app deploy` from the clone. The platform must receive the app commit before it can deploy it. Do not deploy using this parent GitHub repository's commit IDs: they do not exist in the app's platform-managed repository.

## Run

```powershell
npm install
ms auth login
ms app dev
```

Use the authenticated app URL provided by the CLI. The app needs the Office 365 Users connection configured in [ms.config.json](./ms.config.json) and permission to read user profiles, managers, and direct reports. A plain Vite preview outside the managed runtime cannot supply the authenticated connector host; the app displays a connection error rather than sample data.

## Explore

- The app starts with your own profile and follows managers until Microsoft Entra returns a missing-manager (404) response. That highest recorded manager appears at the top, with their direct reports underneath: two initial layers when reports exist.
- Select a person's name or **Explore** to fetch their direct reports and add a layer. Ancestors and siblings remain visible; selecting another branch replaces the previously expanded branch below that level.
- Use the reporting-path links or **Back to the top** to navigate. **Refresh** reloads the reporting chain and tree from the directory.
- **View profile** retrieves the selected person's full name, title, office location, email, work/mobile phone numbers, and department. Missing fields are explicitly labeled. Close with the close button or Escape.
- Wide teams scroll horizontally inside the tree; all controls work with keyboard focus.

The top person is only the company leader if the directory's manager relationships lead to that person. Disconnected reporting chains and multiple roots cannot be inferred as a single company hierarchy. Permission, throttling, malformed data, and circular relationships are surfaced as errors, not treated as missing managers. Each connector request times out after 30 seconds with connection guidance rather than leaving the app loading indefinitely.

The generated connector exposes a direct-reports request with a maximum page size of 999, but no continuation parameter. If the service returns a continuation link or token, the app explicitly rejects the incomplete team. A paginated Microsoft Graph connection is required to support those larger teams; the app never silently presents a partial page as the complete team. Profile data is held only in component memory; it is not saved to local storage.

## Validate

```powershell
npm run build
npm run lint
node --experimental-strip-types --test tests\directory.test.mjs
```

The focused tests use a fake connector to exercise hierarchy resolution, error handling, report validation, and profile fields without sending directory information anywhere.
