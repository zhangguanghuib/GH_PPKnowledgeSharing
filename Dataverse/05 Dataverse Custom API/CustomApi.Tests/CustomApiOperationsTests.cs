using System;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using Moq;
using Xunit;

namespace DataverseCustomApi.Tests
{
    public sealed class CustomApiOperationsTests
    {
        [Fact]
        public void CreatesApiWithRequiredInputAndOutputInOneRequest()
        {
            Guid pluginId = Guid.NewGuid();
            Guid apiId = Guid.NewGuid();
            var service = CreateService(pluginId);
            CreateRequest? captured = null;
            var response = new CreateResponse();
            response.Results["id"] = apiId;
            service.Setup(s => s.Execute(It.IsAny<CreateRequest>()))
                .Callback<OrganizationRequest>(r => captured = (CreateRequest)r)
                .Returns(response);

            Assert.Equal(apiId, new CustomApiOperations(service.Object).Create(pluginId, "CustomAPIExample"));

            var request = Assert.IsType<CreateRequest>(captured);
            Assert.Equal("CustomAPIExample", request["SolutionUniqueName"]);
            Entity api = request.Target;
            Assert.Equal("customapi", api.LogicalName);
            Assert.Equal("sample_HelloWorld", api["uniquename"]);
            Assert.Equal(pluginId, api.GetAttributeValue<EntityReference>("plugintypeid").Id);
            Assert.False(api.GetAttributeValue<bool>("isfunction"));
            Assert.False(api.GetAttributeValue<bool>("isprivate"));
            Assert.Equal(0, api.GetAttributeValue<OptionSetValue>("bindingtype").Value);
            Assert.Equal(0, api.GetAttributeValue<OptionSetValue>("allowedcustomprocessingsteptype").Value);
            Assert.False(api.GetAttributeValue<BooleanManagedProperty>("iscustomizable").Value);
            Entity input = Assert.Single(api.RelatedEntities[
                new Relationship("customapi_customapirequestparameter")].Entities);
            Assert.Equal("Name", input["uniquename"]);
            Assert.Equal(10, input.GetAttributeValue<OptionSetValue>("type").Value);
            Assert.False(input.GetAttributeValue<bool>("isoptional"));
            Assert.False(input.GetAttributeValue<BooleanManagedProperty>("iscustomizable").Value);
            Entity output = Assert.Single(api.RelatedEntities[
                new Relationship("customapi_customapiresponseproperty")].Entities);
            Assert.Equal("Greeting", output["uniquename"]);
            Assert.Equal(10, output.GetAttributeValue<OptionSetValue>("type").Value);
            Assert.False(output.GetAttributeValue<BooleanManagedProperty>("iscustomizable").Value);
            service.Verify(s => s.Execute(It.IsAny<OrganizationRequest>()), Times.Once);
        }

        [Fact]
        public void ExistingApiIsNotOverwritten()
        {
            Guid pluginId = Guid.NewGuid();
            var service = CreateService(pluginId);
            service.Setup(s => s.RetrieveMultiple(It.Is<QueryBase>(q =>
                    q is QueryExpression && ((QueryExpression)q).EntityName == "customapi")))
                .Returns(new EntityCollection(new[] { new Entity("customapi", Guid.NewGuid()) }));

            Assert.Throws<InvalidOperationException>(
                () => new CustomApiOperations(service.Object).Create(pluginId, "CustomAPIExample"));

            service.Verify(s => s.Execute(It.IsAny<OrganizationRequest>()), Times.Never);
        }

        [Fact]
        public void WrongPluginTypeIsRejectedBeforeCreatingMetadata()
        {
            Guid pluginId = Guid.NewGuid();
            var service = CreateService(pluginId);
            service.Setup(s => s.Retrieve("plugintype", pluginId, It.IsAny<ColumnSet>()))
                .Returns(new Entity("plugintype", pluginId) { ["typename"] = "Other.Plugin" });

            Assert.Throws<InvalidOperationException>(
                () => new CustomApiOperations(service.Object).Create(pluginId, "CustomAPIExample"));

            service.Verify(s => s.Execute(It.IsAny<OrganizationRequest>()), Times.Never);
        }

        [Fact]
        public void InvokesRegisteredMessageWithExactParameterName()
        {
            var service = new Mock<IOrganizationService>(MockBehavior.Strict);
            var response = new OrganizationResponse();
            response.Results["Greeting"] = "Hello, Ada!";
            service.Setup(s => s.Execute(It.Is<OrganizationRequest>(r =>
                    r.RequestName == "sample_HelloWorld"
                    && r.Parameters.Count == 1 && (string)r["Name"] == "Ada")))
                .Returns(response);

            Assert.Equal("Hello, Ada!", new CustomApiOperations(service.Object).Invoke("Ada"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(42)]
        public void MissingOrInvalidOutputDoesNotReportSuccess(object? value)
        {
            var service = new Mock<IOrganizationService>();
            var response = new OrganizationResponse();
            if (value != null)
                response.Results["Greeting"] = value;
            service.Setup(s => s.Execute(It.IsAny<OrganizationRequest>())).Returns(response);

            Assert.Throws<InvalidOperationException>(
                () => new CustomApiOperations(service.Object).Invoke("Ada"));
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t ")]
        public void BlankNameIsRejectedWithoutConnecting(string name)
        {
            var service = new Mock<IOrganizationService>(MockBehavior.Strict);

            Assert.Throws<ArgumentException>(() => new CustomApiOperations(service.Object).Invoke(name));
        }

        private static Mock<IOrganizationService> CreateService(Guid pluginId)
        {
            var service = new Mock<IOrganizationService>(MockBehavior.Strict);
            service.Setup(s => s.Retrieve("plugintype", pluginId, It.IsAny<ColumnSet>()))
                .Returns(new Entity("plugintype", pluginId)
                {
                    ["typename"] = "DataverseCustomApi.HelloWorldPlugin"
                });
            service.Setup(s => s.RetrieveMultiple(It.Is<QueryBase>(q =>
                    q is QueryExpression && ((QueryExpression)q).EntityName == "customapi"
                    && ((QueryExpression)q).Criteria.Conditions.Any(c =>
                        c.AttributeName == "uniquename"
                        && c.Operator == ConditionOperator.Equal
                        && (string)c.Values[0] == "sample_HelloWorld"))))
                .Returns(new EntityCollection());
            return service;
        }
    }
}
