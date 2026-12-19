using System;
using System.Linq;
using Microsoft.Xrm.Sdk;

namespace CustomAPIExamples
{
    public sealed class Sample_CustomAPIExample : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            if (serviceProvider == null)
                throw new ArgumentNullException(nameof(serviceProvider));

            var tracing = serviceProvider.GetService(typeof(ITracingService)) as ITracingService
                ?? throw new InvalidPluginExecutionException("The tracing service is unavailable.");
            var context = serviceProvider.GetService(typeof(IPluginExecutionContext)) as IPluginExecutionContext
                ?? throw new InvalidPluginExecutionException("The execution context is unavailable.");

            if ((context.MessageName != "sample_CustomAPIExample"
                    && context.MessageName != "aia_CustomAPIExample")
                || context.Stage != 30)
            {
                tracing.Trace("String reversal skipped: unexpected message {0}, stage {1}.",
                    context.MessageName, context.Stage);
                return;
            }

            if (!context.InputParameters.TryGetValue("StringParameter", out var value)
                || (value != null && !(value is string)))
            {
                tracing.Trace("StringParameter is missing or is not a string.");
                throw new InvalidPluginExecutionException("StringParameter must be supplied as a string.");
            }

            if (value is string input && input.Length != 0)
                context.OutputParameters["StringProperty"] = new string(input.Reverse().ToArray());
        }
    }
}
