using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Identity.Client;

if (!Uri.TryCreate(Environment.GetEnvironmentVariable("DATAVERSE_URL"), UriKind.Absolute, out var org) ||
    org.Scheme != Uri.UriSchemeHttps || !org.IsDefaultPort || org.UserInfo.Length != 0 ||
    org.PathAndQuery != "/" || org.Fragment.Length != 0 ||
    !Regex.IsMatch(org.IdnHost, @"^[a-z0-9-]+\.crm[0-9]*\.dynamics\.com$", RegexOptions.IgnoreCase) ||
    !Guid.TryParse(Environment.GetEnvironmentVariable("DATAVERSE_CLIENT_ID"), out var clientId) || clientId == Guid.Empty ||
    !Guid.TryParse(Environment.GetEnvironmentVariable("DATAVERSE_TENANT_ID"), out var tenantId) || tenantId == Guid.Empty)
{
    Console.Error.WriteLine("Set DATAVERSE_URL to an HTTPS Dataverse organization URL and DATAVERSE_CLIENT_ID and DATAVERSE_TENANT_ID to nonempty GUIDs.");
    return 2;
}

var organizationUrl = org.GetLeftPart(UriPartial.Authority);
var app = PublicClientApplicationBuilder.Create(clientId.ToString("D"))
    .WithAuthority(AzureCloudInstance.AzurePublic, tenantId.ToString("D"))
    .WithRedirectUri("http://localhost")
    .Build();

AuthenticationResult signIn;
try
{
    Console.WriteLine("Opening Microsoft sign-in in your browser...");
    signIn = await app.AcquireTokenInteractive([organizationUrl + "/user_impersonation"])
        .WithUseEmbeddedWebView(false)
        .WithPrompt(Prompt.ForceLogin)
        .ExecuteAsync();
}
catch (MsalException ex)
{
    Console.Error.WriteLine($"Microsoft sign-in failed ({ex.ErrorCode}). Verify the tenant, desktop redirect URI, and Dynamics CRM delegated permission.");
    return 1;
}

using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(org, "/api/data/v9.2/aia_WebAccessProbe"))
{
    Content = JsonContent.Create(new { })
};
request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", signIn.AccessToken);
request.Headers.Accept.ParseAdd("application/json");
request.Headers.Add("OData-Version", "4.0");

try
{
    using var response = await client.SendAsync(request);
    if (!response.IsSuccessStatusCode)
    {
        Console.Error.WriteLine($"Dataverse returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).");
        if ((int)response.StatusCode == 403)
        {
            Console.Error.WriteLine("The signed-in user needs access to the environment and the Publish Customizations privilege.");
        }
        return 1;
    }

    using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    if (body.RootElement.ValueKind != JsonValueKind.Object ||
        !body.RootElement.TryGetProperty("HttpStatusCode", out var code) ||
        code.ValueKind != JsonValueKind.Number || !code.TryGetInt32(out var status) ||
        status is < 200 or >= 300)
    {
        Console.Error.WriteLine("Dataverse did not return a successful external HttpStatusCode.");
        return 1;
    }

    Console.WriteLine($"Plug-in completed. External HTTP status: {status}");
    return 0;
}
catch (HttpRequestException ex)
{
    Console.Error.WriteLine($"Could not reach the Dataverse action: {ex.Message}");
    return 1;
}
catch (TaskCanceledException)
{
    Console.Error.WriteLine("The Dataverse action did not respond within 45 seconds.");
    return 1;
}
catch (JsonException)
{
    Console.Error.WriteLine("Dataverse returned an invalid JSON response.");
    return 1;
}
