using System;
using Microsoft.Xrm.Sdk;

namespace DataverseCustomApi
{
    public sealed class HelloWorldPlugin : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            if (serviceProvider == null)
                throw new ArgumentNullException(nameof(serviceProvider));

            var tracing = serviceProvider.GetService(typeof(ITracingService)) as ITracingService
                ?? throw new InvalidPluginExecutionException("The tracing service is unavailable.");
            var context = serviceProvider.GetService(typeof(IPluginExecutionContext)) as IPluginExecutionContext
                ?? throw new InvalidPluginExecutionException("The execution context is unavailable.");

            if (!string.Equals(context.MessageName, ApiContract.MessageName, StringComparison.Ordinal)
                || context.Stage != 30)
            {
                tracing.Trace("HelloWorldPlugin: unexpected message {0}, stage {1}.",
                    context.MessageName, context.Stage);
                throw new InvalidPluginExecutionException(
                    "HelloWorldPlugin must be the main operation of sample_HelloWorld.");
            }

            if (!context.InputParameters.TryGetValue(ApiContract.NameParameter, out var value)
                || !(value is string name) || string.IsNullOrWhiteSpace(name))
            {
                tracing.Trace("HelloWorldPlugin: Name is missing, blank, or not a string.");
                throw new InvalidPluginExecutionException("Name must be a non-empty string.");
            }

            context.OutputParameters[ApiContract.GreetingProperty] = $"Hello, {name.Trim()}!";
            tracing.Trace("HelloWorldPlugin completed.");
        }
    }
}
