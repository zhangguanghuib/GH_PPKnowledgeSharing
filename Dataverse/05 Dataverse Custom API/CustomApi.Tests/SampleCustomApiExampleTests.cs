using System;
using CustomAPIExamples;
using Microsoft.Xrm.Sdk;
using Moq;
using Xunit;

namespace DataverseCustomApi.Tests
{
    public sealed class SampleCustomApiExampleTests
    {
        [Theory]
        [InlineData("sample_CustomAPIExample", "Dataverse", "esrevataD")]
        [InlineData("sample_CustomAPIExample", " Ab", "bA ")]
        [InlineData("aia_CustomAPIExample", "Dataverse", "esrevataD")]
        public void ReversesStringParameterIntoStringProperty(string message, string input, string expected)
        {
            var output = new ParameterCollection();
            Execute(message, 30, new ParameterCollection { ["StringParameter"] = input }, output);

            Assert.Equal(expected, output["StringProperty"]);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void NullOrEmptyInputLeavesOutputUnset(string? input)
        {
            var output = new ParameterCollection();
            Execute("sample_CustomAPIExample", 30, new ParameterCollection { ["StringParameter"] = input }, output);

            Assert.Empty(output);
        }

        [Theory]
        [InlineData("sample_HelloWorld", 30)]
        [InlineData("sample_CustomAPIExample", 40)]
        public void SkipsOtherMessagesAndStages(string message, int stage)
        {
            var output = new ParameterCollection();
            Execute(message, stage, new ParameterCollection { ["StringParameter"] = "abc" }, output);

            Assert.Empty(output);
        }

        [Theory]
        [InlineData(null)]
        [InlineData(42)]
        public void RejectsMissingOrWrongType(object? value)
        {
            var input = new ParameterCollection();
            if (value != null)
                input["StringParameter"] = value;

            Assert.Throws<InvalidPluginExecutionException>(
                () => Execute("sample_CustomAPIExample", 30, input, new ParameterCollection()));
        }

        private static void Execute(string message, int stage, ParameterCollection input, ParameterCollection output)
        {
            var context = new Mock<IPluginExecutionContext>();
            context.SetupGet(c => c.MessageName).Returns(message);
            context.SetupGet(c => c.Stage).Returns(stage);
            context.SetupGet(c => c.InputParameters).Returns(input);
            context.SetupGet(c => c.OutputParameters).Returns(output);
            var provider = new Mock<IServiceProvider>();
            provider.Setup(p => p.GetService(typeof(IPluginExecutionContext))).Returns(context.Object);
            provider.Setup(p => p.GetService(typeof(ITracingService))).Returns(Mock.Of<ITracingService>());

            new Sample_CustomAPIExample().Execute(provider.Object);
        }
    }
}
