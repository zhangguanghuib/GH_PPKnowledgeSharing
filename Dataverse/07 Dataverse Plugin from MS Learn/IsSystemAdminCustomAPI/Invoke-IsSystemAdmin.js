// Paste into the Edge DevTools Console of the signed-in Dataverse model-driven app.
(async () => {
  const organizationUrl = "https://YOUR-ORG.crm.dynamics.com";
  if (location.origin !== new URL(organizationUrl).origin) {
    throw new Error("Set organizationUrl and run this snippet from the matching signed-in Dataverse app.");
  }

  const targetUserId = ""; // Leave blank to test yourself, or enter a Dataverse systemuserid.
  const root = "/api/data/v9.2";

  async function get(path) {
    const response = await fetch(`${root}/${path}`, {
      headers: { Accept: "application/json" }
    });
    if (!response.ok) {
      throw new Error(`Dataverse HTTP ${response.status}: ${await response.text()}`);
    }
    return response.json();
  }

  const userId = targetUserId.trim() || (await get("WhoAmI")).UserId;
  if (typeof userId !== "string" || !/^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(userId)) {
    throw new Error("Expected a Dataverse systemuserid GUID.");
  }

  const { HasRole } = await get(`systemusers(${userId})/Microsoft.Dynamics.CRM.aia_IsSystemAdmin()`);
  if (typeof HasRole !== "boolean") {
    throw new Error("Dataverse did not return a Boolean HasRole.");
  }
  console.log("HasRole:", HasRole);
})().catch(error => console.error(error));
