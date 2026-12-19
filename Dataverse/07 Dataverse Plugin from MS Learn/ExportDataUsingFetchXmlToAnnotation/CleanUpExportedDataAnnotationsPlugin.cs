using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using static FetchXmlAnnotationSample.ExportDataUsingFetchXmlToAnnotationPlugin;

namespace FetchXmlAnnotationSample
{
    public sealed class CleanUpExportedDataAnnotationsPlugin : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            if (!context.InputParameters.TryGetValue("AnnotationId", out var input) ||
                !(input is Guid annotationId) || annotationId == Guid.Empty)
            {
                throw new InvalidPluginExecutionException("The AnnotationId returned by the export action is required.");
            }

            var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = factory.CreateOrganizationService(context.UserId);
            var query = new QueryExpression("annotation")
            {
                TopCount = 1,
                ColumnSet = new ColumnSet("annotationid", "notetext")
            };
            query.Criteria.AddCondition("annotationid", ConditionOperator.Equal, annotationId);
            query.Criteria.AddCondition("ownerid", ConditionOperator.Equal, context.UserId);
            query.Criteria.AddCondition("createdby", ConditionOperator.Equal, context.UserId);
            query.Criteria.AddCondition("subject", ConditionOperator.Equal, Subject);
            query.Criteria.AddCondition("filename", ConditionOperator.Equal, FileName);

            var records = service.RetrieveMultiple(query).Entities;
            if (records.Count != 1 || records[0].GetAttributeValue<string>("notetext") != Marker)
            {
                throw new InvalidPluginExecutionException("The ID does not identify an export note created and owned by the caller.");
            }
            service.Delete("annotation", annotationId);
        }
    }
}
