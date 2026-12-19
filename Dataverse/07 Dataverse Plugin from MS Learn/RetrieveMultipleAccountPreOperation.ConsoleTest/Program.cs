using System.Text.Json;
using System.Text.RegularExpressions;
using Azure.Core;
using Azure.Identity;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

const int active = 0;
const int inactive = 1;

if (args.Length == 0)
{
    args =
    [
        Environment.GetEnvironmentVariable("DATAVERSE_URL") ?? "",
        "f0cf3d7c-09a9-f111-aaab-000d3a13a7d5", // Active Account
        "2d4b81ac-adb9-f111-aaad-7ced8dcc5f72"  // Inactive Account
    ];
}

if (args.Length is < 3 or > 4 ||
    (args.Length == 4 && args[3] != "--baseline") ||
    !Uri.TryCreate(args[0], UriKind.Absolute, out var org) ||
    org.Scheme != Uri.UriSchemeHttps || !org.IsDefaultPort || org.UserInfo.Length != 0 ||
    org.PathAndQuery != "/" || org.Fragment.Length != 0 ||
    !Regex.IsMatch(org.IdnHost, @"^[a-z0-9-]+\.crm[0-9]*\.dynamics\.com$", RegexOptions.IgnoreCase) ||
    !Guid.TryParse(args[1], out var activeId) || activeId == Guid.Empty ||
    !Guid.TryParse(args[2], out var inactiveId) || inactiveId == Guid.Empty || inactiveId == activeId)
{
    Console.Error.WriteLine("Set DATAVERSE_URL and run without arguments for the default test Accounts, or pass: <https://org.crm.dynamics.com> <active-guid> <inactive-guid> [--baseline]");
    return 2;
}

var baseline = args.Length == 4;
var credential = new AzureCliCredential();
var scope = new TokenRequestContext(new[] { $"{org.GetLeftPart(UriPartial.Authority)}/.default" });
async Task<string> GetTokenAsync() => (await credential.GetTokenAsync(scope, CancellationToken.None)).Token;

using var service = new ServiceClient(org, _ => GetTokenAsync(), useUniqueInstance: true);
if (!service.IsReady)
{
    Console.Error.WriteLine($"Cannot connect to Dataverse. Confirm az login and environment access. {service.LastError}");
    return 1;
}

var activeAccount = await service.RetrieveAsync("account", activeId, new ColumnSet("statecode"));
var inactiveAccount = await service.RetrieveAsync("account", inactiveId, new ColumnSet("statecode"));
if (activeAccount.GetAttributeValue<OptionSetValue>("statecode")?.Value != active ||
    inactiveAccount.GetAttributeValue<OptionSetValue>("statecode")?.Value != inactive)
{
    Console.Error.WriteLine("The fixture Account IDs do not match the requested active and inactive states.");
    return 1;
}

var failed = false;
var byAttribute = new QueryByAttribute("account") { ColumnSet = new ColumnSet("accountid") };
byAttribute.AddAttributeValue("accountid", inactiveId);
AssertIds("SDK QueryByAttribute (inactive fixture)", new[] { inactiveId }, await SdkIdsAsync(byAttribute));

foreach (var explicitlyInactive in new[] { false, true })
{
    var scenario = explicitlyInactive ? "inactive-only filter" : "both fixture IDs";
    var expected = !baseline ? new[] { activeId }
        : explicitlyInactive ? new[] { inactiveId } : new[] { activeId, inactiveId };

    var expression = new QueryExpression("account") { ColumnSet = new ColumnSet("accountid") };
    expression.Criteria.AddCondition("accountid", ConditionOperator.In, activeId, inactiveId);
    if (explicitlyInactive)
    {
        expression.Criteria.AddCondition("statecode", ConditionOperator.Equal, inactive);
    }

    var fetchStatus = explicitlyInactive ? "<condition attribute='statecode' operator='eq' value='1' />" : "";
    var fetchXml = $"""
        <fetch><entity name='account'><attribute name='accountid' />
          <filter type='and'>
            <condition attribute='accountid' operator='in'><value>{activeId:D}</value><value>{inactiveId:D}</value></condition>
            {fetchStatus}
          </filter>
        </entity></fetch>
        """;
    var odataFilter = $"(accountid eq {activeId:D} or accountid eq {inactiveId:D})";
    if (explicitlyInactive)
    {
        odataFilter += " and statecode eq 1";
    }

    AssertIds($"SDK QueryExpression ({scenario})", expected, await SdkIdsAsync(expression));
    AssertIds($"SDK FetchExpression ({scenario})", expected, await SdkIdsAsync(new FetchExpression(fetchXml)));
    AssertIds($"Web API OData ({scenario})", expected,
        await WebIdsAsync($"$select=accountid&$filter={Uri.EscapeDataString(odataFilter)}"));
    AssertIds($"Web API FetchXML ({scenario})", expected,
        await WebIdsAsync($"fetchXml={Uri.EscapeDataString(fetchXml)}"));
}

return failed ? 1 : 0;

async Task<Guid[]> SdkIdsAsync(QueryBase query) =>
    (await service.RetrieveMultipleAsync(query)).Entities.Select(account => account.Id).ToArray();

async Task<Guid[]> WebIdsAsync(string query)
{
    // The SDK adds its own headers to this dictionary, so create one per request.
    var headers = new Dictionary<string, List<string>>
    {
        ["Accept"] = ["application/json"],
        ["OData-MaxVersion"] = ["4.0"],
        ["OData-Version"] = ["4.0"],
        ["If-None-Match"] = ["null"],
        ["Cache-Control"] = ["no-cache"]
    };
    using var response = service.ExecuteWebRequest(HttpMethod.Get, $"accounts?{query}", "", headers)
        ?? throw new HttpRequestException($"Dataverse Web API request failed: {service.LastError}");
    response.EnsureSuccessStatusCode();
    using var stream = await response.Content.ReadAsStreamAsync();
    using var body = await JsonDocument.ParseAsync(stream);
    return body.RootElement.GetProperty("value").EnumerateArray()
        .Select(account => account.GetProperty("accountid").GetGuid()).ToArray();
}

void AssertIds(string scenario, Guid[] expected, Guid[] actual)
{
    if (expected.Order().SequenceEqual(actual.Order()))
    {
        Console.WriteLine($"PASS: {scenario} ({actual.Length} row(s))");
        return;
    }

    Console.Error.WriteLine($"FAIL: {scenario}: expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}].");
    failed = true;
}
