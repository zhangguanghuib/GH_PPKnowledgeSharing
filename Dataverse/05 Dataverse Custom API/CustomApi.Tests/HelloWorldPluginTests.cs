using System;
using Microsoft.Xrm.Sdk;
using Moq;
using Xunit;

namespace DataverseCustomApi.Tests
{
    public sealed class HelloWorldPluginTests
    {
        [Theory]
        [InlineData("Ada", "Hello, Ada!")]
        [InlineData("  Ada Lovelace  ", "Hello, Ada Lovelace!")]
        [InlineData("A&B / C", "Hello, A&B / C!")]
        public void ReturnsGreeting(string name, string expected)
        {
            var output = new ParameterCollection();
            var provider = CreateProvider("sample_HelloWorld", 30,
                new ParameterCollection { ["Name"] = name }, output);

            new HelloWorldPlugin().Execute(provider);

            Assert.Equal(expected, output["Greeting"]);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t ")]
        [InlineData(42)]
        public void RejectsInvalidName(object? value)
        {
            var output = new ParameterCollection();
            var input = new ParameterCollection();
            if (value != null)
                input["Name"] = value;
            var provider = CreateProvider("sample_HelloWorld", 30, input, output);

            var error = Assert.Throws<InvalidPluginExecutionException>(
                () => new HelloWorldPlugin().Execute(provider));

            Assert.Equal("Name must be a non-empty string.", error.Message);
            Assert.Empty(output);
        }

        [Theory]
        [InlineData("Create", 30)]
        [InlineData("sample_HelloWorld", 40)]
        public void RejectsIncorrectRegistration(string message, int stage)
        {
            var output = new ParameterCollection();
            var provider = CreateProvider(message, stage,
                new ParameterCollection { ["Name"] = "Ada" }, output);

            Assert.Throws<InvalidPluginExecutionException>(
                () => new HelloWorldPlugin().Execute(provider));
            Assert.Empty(output);
        }

        private static IServiceProvider CreateProvider(
            string message, int stage, ParameterCollection input, ParameterCollection output)
        {
            var context = new Mock<IPluginExecutionContext>();
            context.SetupGet(c => c.MessageName).Returns(message);
            context.SetupGet(c => c.Stage).Returns(stage);
            context.SetupGet(c => c.InputParameters).Returns(input);
            context.SetupGet(c => c.OutputParameters).Returns(output);
            var provider = new Mock<IServiceProvider>();
            provider.Setup(p => p.GetService(typeof(IPluginExecutionContext))).Returns(context.Object);
            provider.Setup(p => p.GetService(typeof(ITracingService))).Returns(Mock.Of<ITracingService>());
            return provider.Object;
        }
    }
}
