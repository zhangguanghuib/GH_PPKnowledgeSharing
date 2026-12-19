using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Identity.Client;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

var accountId = Guid.Parse("f0cf3d7c-09a9-f111-aaab-000d3a13a7d5");
if (args.Length != 1 || args[0] != "--run")
{
    Console.Error.WriteLine("Pass --run to create, verify, and delete one temporary CSV note in the configured Dataverse environment.");
    return 2;
}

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

string[] scopes = [$"{org.GetLeftPart(UriPartial.Authority)}/user_impersonation"];
var app = PublicClientApplicationBuilder.Create(clientId.ToString("D"))
    .WithAuthority(AzureCloudInstance.AzurePublic, tenantId.ToString("D"))
    .WithRedirectUri("http://localhost")
    .Build();

AuthenticationResult signIn;
try
{
    Console.WriteLine("Opening Microsoft sign-in in your browser...");
    signIn = await app.AcquireTokenInteractive(scopes)
        .WithUseEmbeddedWebView(false)
        .WithPrompt(Prompt.ForceLogin)
        .ExecuteAsync();
}
catch (MsalException ex)
{
    Console.Error.WriteLine($"Microsoft sign-in failed ({ex.ErrorCode}). Verify the tenant, desktop redirect URI, and Dynamics CRM delegated permission.");
    return 1;
}

using var service = new ServiceClient(org,
    async _ => (await app.AcquireTokenSilent(scopes, signIn.Account).ExecuteAsync()).AccessToken,
    useUniqueInstance: true);
if (!service.IsReady)
{
    Console.Error.WriteLine($"Dataverse connection failed. Check that the signed-in account has access to the configured environment. {service.LastError}");
    return 1;
}

var export = new OrganizationRequest("aia_ExportDataUsingFetchXmlToAnnotation")
{
    ["FetchXml"] = $"""
        <fetch top='1'>
          <entity name='account'>
            <attribute name='accountid'/>
            <filter><condition attribute='accountid' operator='eq' value='{accountId:D}'/></filter>
          </entity>
        </fetch>
        """
};
var response = await service.ExecuteAsync(export);
var hasAnnotationId = response.Results.TryGetValue("AnnotationId", out var value);
if (!hasAnnotationId || value is not Guid annotationId || annotationId == Guid.Empty)
{
    var detail = !hasAnnotationId ? "missing" : value switch
    {
        null => "null",
        Guid => "empty GUID",
        _ => $"unexpected type {value.GetType().FullName}"
    };
    var keys = response.Results.Count == 0 ? "(none)" : string.Join(", ", response.Results.Keys);
    throw new InvalidOperationException(
        $"The export action did not return a nonempty AnnotationId ({detail}). Response keys: {keys}. " +
        "Cleanup was not attempted. Check Dataverse for a test note before rerunning.");
}
Console.WriteLine($"Export created temporary note: {annotationId:D}");

var lookup = new QueryExpression("annotation")
{
    ColumnSet = new ColumnSet("filename", "mimetype", "documentbody"),
    TopCount = 1
};
lookup.Criteria.AddCondition("annotationid", ConditionOperator.Equal, annotationId);

try
{
    var note = (await service.RetrieveMultipleAsync(lookup)).Entities.Single();
    var csv = new UTF8Encoding(false, true).GetString(Convert.FromBase64String(note.GetAttributeValue<string>("documentbody")));
    using var text = new StringReader(csv);
    var header = text.ReadLine();
    var row = text.ReadLine();
    if (note.GetAttributeValue<string>("filename") != "exportdatausingfetchxml.csv" ||
        note.GetAttributeValue<string>("mimetype") != "text/csv" ||
        header != "\"accountid\"" || row is null || row.Length != 38 || row[0] != '"' || row[37] != '"' ||
        !Guid.TryParseExact(row[1..^1], "D", out var exportedId) || exportedId != accountId ||
        text.ReadLine() is not null)
    {
        throw new InvalidOperationException("The exported note did not contain the expected one-row Account ID CSV.");
    }
    Console.WriteLine("PASS: export returned the expected UTF-8 CSV attachment.");
}
finally
{
    var cleanup = new OrganizationRequest("aia_CleanupExportedDataAnnotations")
    {
        ["AnnotationId"] = annotationId
    };
    await service.ExecuteAsync(cleanup);
    if ((await service.RetrieveMultipleAsync(lookup)).Entities.Count != 0)
    {
        throw new InvalidOperationException($"Cleanup returned but note {annotationId:D} is still readable.");
    }
    Console.WriteLine("PASS: scoped cleanup removed the temporary note.");
}
return 0;
