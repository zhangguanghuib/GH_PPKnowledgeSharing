using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;

namespace DataverseCustomApi
{
    public sealed class CustomApiOperations
    {
        private readonly IOrganizationService service;

        public CustomApiOperations(IOrganizationService service)
        {
            this.service = service ?? throw new ArgumentNullException(nameof(service));
        }

        public Guid Create(Guid pluginTypeId, string solutionUniqueName)
        {
            if (pluginTypeId == Guid.Empty)
                throw new ArgumentException("Specify a registered plug-in type ID.", nameof(pluginTypeId));
            if (string.IsNullOrWhiteSpace(solutionUniqueName))
                throw new ArgumentException("Specify an unmanaged solution unique name.", nameof(solutionUniqueName));

            var pluginType = service.Retrieve("plugintype", pluginTypeId, new ColumnSet("typename"));
            if (pluginType.GetAttributeValue<string>("typename") != ApiContract.PluginTypeName)
                throw new InvalidOperationException(
                    $"The plug-in type must be {ApiContract.PluginTypeName}.");

            var query = new QueryExpression("customapi")
            {
                ColumnSet = new ColumnSet("customapiid"),
                TopCount = 1
            };
            query.Criteria.AddCondition("uniquename", ConditionOperator.Equal, ApiContract.MessageName);
            if (service.RetrieveMultiple(query).Entities.Count != 0)
                throw new InvalidOperationException(
                    $"{ApiContract.MessageName} already exists. This command does not overwrite existing APIs.");

            var api = new Entity("customapi")
            {
                ["uniquename"] = ApiContract.MessageName,
                ["name"] = ApiContract.MessageName,
                ["displayname"] = "Hello World",
                ["description"] = "Returns a greeting for the supplied name.",
                ["bindingtype"] = new OptionSetValue(0),
                ["allowedcustomprocessingsteptype"] = new OptionSetValue(0),
                ["isfunction"] = false,
                ["isprivate"] = false,
                ["workflowsdkstepenabled"] = false,
                ["iscustomizable"] = new BooleanManagedProperty(false),
                ["plugintypeid"] = new EntityReference("plugintype", pluginTypeId)
            };

            var input = new Entity("customapirequestparameter")
            {
                ["uniquename"] = ApiContract.NameParameter,
                ["name"] = ApiContract.MessageName + "." + ApiContract.NameParameter,
                ["displayname"] = "Name",
                ["description"] = "A non-blank name to greet.",
                ["type"] = new OptionSetValue(10),
                ["isoptional"] = false,
                ["iscustomizable"] = new BooleanManagedProperty(false)
            };
            var output = new Entity("customapiresponseproperty")
            {
                ["uniquename"] = ApiContract.GreetingProperty,
                ["name"] = ApiContract.MessageName + "." + ApiContract.GreetingProperty,
                ["displayname"] = "Greeting",
                ["description"] = "The generated greeting.",
                ["type"] = new OptionSetValue(10),
                ["iscustomizable"] = new BooleanManagedProperty(false)
            };

            // Deep creation keeps the API and its contract in one Dataverse operation.
            api.RelatedEntities.Add(new Relationship("customapi_customapirequestparameter"),
                new EntityCollection(new[] { input }));
            api.RelatedEntities.Add(new Relationship("customapi_customapiresponseproperty"),
                new EntityCollection(new[] { output }));

            var request = new CreateRequest { Target = api };
            request["SolutionUniqueName"] = solutionUniqueName;
            var response = (CreateResponse)service.Execute(request);
            if (response.id == Guid.Empty)
                throw new InvalidOperationException("Dataverse did not return a custom API ID.");
            return response.id;
        }

        public string Invoke(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Name must be a non-empty string.", nameof(name));

            var request = new OrganizationRequest(ApiContract.MessageName)
            {
                [ApiContract.NameParameter] = name
            };
            var response = service.Execute(request);
            if (!response.Results.TryGetValue(ApiContract.GreetingProperty, out var value)
                || !(value is string greeting) || string.IsNullOrWhiteSpace(greeting))
                throw new InvalidOperationException(
                    "The API did not return Greeting. Check its response property and main-operation plug-in.");
            return greeting;
        }
    }
}
