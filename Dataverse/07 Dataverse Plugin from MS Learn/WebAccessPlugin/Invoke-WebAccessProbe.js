// Paste into the DevTools Console of the signed-in Dataverse model-driven app.
(async () => {
  const organizationUrl = "https://YOUR-ORG.crm.dynamics.com";
  if (location.origin !== new URL(organizationUrl).origin) {
    throw new Error("Set organizationUrl and run this snippet from the matching signed-in Dataverse app.");
  }

  const response = await fetch("/api/data/v9.2/aia_WebAccessProbe", {
    method: "POST",
    headers: {
      "Accept": "application/json",
      "Content-Type": "application/json",
      "OData-Version": "4.0"
    },
    body: "{}"
  });

  const body = await response.text();
  console.log("Dataverse HTTP status:", response.status);
  if (!response.ok) {
    throw new Error(`Dataverse action failed (HTTP ${response.status}): ${body}`);
  }

  const result = JSON.parse(body);
  const status = result?.HttpStatusCode;
  if (!Number.isInteger(status) || status < 200 || status >= 300) {
    throw new Error(`Expected a successful external HttpStatusCode, got: ${status}`);
  }
  console.log("External HTTP status:", status);
})().catch(error => console.error(error));
