using System;
using System.Linq;
using System.ServiceModel;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.PowerPlatform.Dataverse.Client.Utils;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace DataverseCustomApi.Query
{
    internal static class Program
    {
        private const string OrganizationUrlVariable = "DATAVERSE_ORGANIZATION_URL";
        private const string DefaultApiUniqueName = "sample_CustomAPIExample";
        private const string Usage = "CustomApi.Query [<Dataverse organization HTTPS URL> <custom API unique name>]";
        private const string SampleOAuthAppId = "51f81489-12ee-4a9e-aaae-a2591f45987d";
        private const string SampleOAuthRedirectUri = "app://58145B91-0C36-4500-8554-080854F2AC97";
        private const string ConnectionError = "Dataverse sign-in did not complete. Check the organization URL and account access, then try again.";

        private static int Main(string[] args)
        {
            if (args.Length == 1 && (args[0] == "--help" || args[0] == "-h"))
            {
                Console.WriteLine(Usage);
                Console.WriteLine($"With no arguments: use {OrganizationUrlVariable} and query {DefaultApiUniqueName}.");
                Console.WriteLine("Sign in when the Microsoft prompt appears.");
                return 0;
            }

            string? organizationUrl = args.Length == 2 ? args[0] : Environment.GetEnvironmentVariable(OrganizationUrlVariable);
            string uniqueName = args.Length == 2 ? args[1] : DefaultApiUniqueName;
            if ((args.Length != 0 && args.Length != 2)
                || !Uri.TryCreate(organizationUrl, UriKind.Absolute, out Uri organization)
                || organization.Scheme != Uri.UriSchemeHttps
                || organization.PathAndQuery != "/" || organization.Fragment.Length != 0
                || organization.UserInfo.Length != 0 || string.IsNullOrWhiteSpace(uniqueName))
            {
                Console.Error.WriteLine($"Usage: {Usage}");
                Console.Error.WriteLine($"Supply both arguments or set {OrganizationUrlVariable} to the organization HTTPS URL.");
                return 2;
            }

            try
            {
                string connectionString = $"AuthType=OAuth;Url={organization.AbsoluteUri};"
                    + $"AppId={SampleOAuthAppId};RedirectUri={SampleOAuthRedirectUri};"
                    + "LoginPrompt=Always;RequireNewInstance=True";
                Console.WriteLine($"Opening Microsoft sign-in for {organization.Host}...");
                using (var client = new ServiceClient(connectionString))
                {
                    if (!client.IsReady)
                    {
                        Console.Error.WriteLine(ConnectionError);
                        return 1;
                    }

                    Console.WriteLine($"Dataverse organization: {client.ConnectedOrgUriActual}");
                    return PrintResults(client, uniqueName);
                }
            }
            catch (FaultException<OrganizationServiceFault> ex)
            {
                Console.Error.WriteLine($"Dataverse error ({ex.Detail.ErrorCode}): {ex.Detail.Message}");
                return 1;
            }
            catch (DataverseConnectionException)
            {
                Console.Error.WriteLine(ConnectionError);
                return 1;
            }
            catch (InvalidOperationException ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }

        private static int PrintResults(IOrganizationService service, string uniqueName)
        {
            var query = new QueryExpression("customapi");
            query.ColumnSet.AddColumns("isprivate", "description", "displayname",
                "executeprivilegename", "iscustomizable", "isfunction",
                "allowedcustomprocessingsteptype", "boundentitylogicalname", "bindingtype",
                "uniquename", "workflowsdkstepenabled");
            query.Criteria.AddCondition("uniquename", ConditionOperator.Equal, uniqueName);

            var request = query.AddLink("customapirequestparameter", "customapiid", "customapiid", JoinOperator.LeftOuter);
            request.EntityAlias = "req";
            request.Columns.AddColumns("description", "displayname", "iscustomizable",
                "logicalentityname", "name", "uniquename", "type", "isoptional");

            var response = query.AddLink("customapiresponseproperty", "customapiid", "customapiid", JoinOperator.LeftOuter);
            response.EntityAlias = "resp";
            response.Columns.AddColumns("description", "displayname", "iscustomizable",
                "logicalentityname", "name", "uniquename", "type");

            var plugin = query.AddLink("plugintype", "plugintypeid", "plugintypeid", JoinOperator.LeftOuter);
            plugin.EntityAlias = "plugintype";
            plugin.Columns.AddColumns("name", "assemblyname", "version", "plugintypeid", "typename");

            EntityCollection results = service.RetrieveMultiple(query);
            if (results.Entities.Count == 0)
            {
                Console.Error.WriteLine($"No custom API found with unique name '{uniqueName}'.");
                return 1;
            }

            foreach (Entity row in results.Entities)
            {
                Console.WriteLine($"Custom API {row.Id}:");
                foreach (var attribute in row.Attributes.OrderBy(attribute => attribute.Key, StringComparer.Ordinal))
                {
                    object value = attribute.Value is AliasedValue alias ? alias.Value : attribute.Value;
                    Console.WriteLine($"  {attribute.Key}: {FormatValue(value)}");
                }
            }

            if (results.MoreRecords)
            {
                Console.Error.WriteLine("The joined query returned more rows than fit in one Dataverse page.");
                return 1;
            }

            Console.WriteLine($"Joined rows: {results.Entities.Count}");
            return 0;
        }

        private static object? FormatValue(object? value) => value switch
        {
            OptionSetValue option => option.Value,
            BooleanManagedProperty property => property.Value,
            _ => value
        };
    }
}
