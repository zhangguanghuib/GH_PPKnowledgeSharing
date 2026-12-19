using System;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Xrm.Sdk;

namespace WebAccessSample
{
    public sealed class HttpClientPlugin : IPlugin
    {
        private static readonly Uri ProbeUri = new Uri("https://www.microsoft.com/robots.txt");

        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            try
            {
                using (var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
                using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) })
                {
                    client.DefaultRequestHeaders.ConnectionClose = true;
                    using (var response = client.GetAsync(ProbeUri, HttpCompletionOption.ResponseHeadersRead)
                        .GetAwaiter().GetResult())
                    {
                        tracing.Trace("Web access probe returned HTTP {0}.", (int)response.StatusCode);
                        response.EnsureSuccessStatusCode();
                        context.OutputParameters["HttpStatusCode"] = (int)response.StatusCode;
                    }
                }
            }
            catch (TaskCanceledException ex)
            {
                tracing.Trace("Web access probe timed out waiting for response headers.");
                throw new InvalidPluginExecutionException("The web access probe did not receive response headers within 15 seconds.", ex);
            }
            catch (HttpRequestException ex)
            {
                tracing.Trace("Web access probe failed: {0}", ex.Message);
                throw new InvalidPluginExecutionException("The web access probe failed. Check the Dataverse plug-in trace log.", ex);
            }
        }
    }
}
