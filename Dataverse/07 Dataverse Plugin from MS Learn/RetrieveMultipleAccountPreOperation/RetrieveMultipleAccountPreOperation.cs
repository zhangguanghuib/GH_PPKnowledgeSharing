using System;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace AccountQuerySample
{
    public sealed class RetrieveMultipleAccountPreOperation : IPlugin
    {
        private const string Account = "account";
        private const string StateCode = "statecode";
        private const int Inactive = 1;

        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            if (context.Stage != 20 || context.MessageName != "RetrieveMultiple" ||
                context.PrimaryEntityName != Account || !context.InputParameters.Contains("Query"))
            {
                return;
            }

            var query = context.InputParameters["Query"] as QueryBase;
            if (query is QueryByAttribute)
            {
                var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
                tracing.Trace("RetrieveMultipleAccountPreOperation: QueryByAttribute left unchanged.");
            }

            Rewrite(query);
        }

        private static void Rewrite(QueryBase query)
        {
            if (query is QueryExpression expression && expression.EntityName == Account)
            {
                var callerCriteria = expression.Criteria;
                RemoveRootStateConditions(callerCriteria);

                // Wrap the caller's criteria so a top-level OR cannot bypass the status restriction.
                var criteria = new FilterExpression(LogicalOperator.And);
                criteria.AddCondition(StateCode, ConditionOperator.NotEqual, Inactive);
                if (HasPredicates(callerCriteria))
                {
                    criteria.AddFilter(callerCriteria);
                }
                expression.Criteria = criteria;
            }
            else if (query is FetchExpression fetch)
            {
                var document = XDocument.Parse(fetch.Query);
                var entity = document.Root?.Element("entity");
                if ((string)entity?.Attribute("name") != Account)
                {
                    return;
                }

                var rootAlias = (string)entity.Attribute("alias");
                foreach (var filter in entity.Elements("filter").ToList())
                {
                    if (RemoveRootStateConditions(filter, rootAlias) && !filter.HasElements)
                    {
                        filter.Remove();
                    }
                }

                entity.Add(new XElement("filter", new XAttribute("type", "and"),
                    new XElement("condition", new XAttribute("attribute", StateCode),
                        new XAttribute("operator", "neq"), new XAttribute("value", Inactive))));
                fetch.Query = document.ToString(SaveOptions.DisableFormatting);
            }
        }

        private static bool HasPredicates(FilterExpression filter) =>
            filter.Conditions.Count > 0 || filter.Filters.Count > 0 || filter.AnyAllFilterLinkEntity != null;

        private static bool RemoveRootStateConditions(FilterExpression filter)
        {
            bool changed = false;
            for (int i = filter.Conditions.Count - 1; i >= 0; i--)
            {
                var condition = filter.Conditions[i];
                if (condition.AttributeName == StateCode && string.IsNullOrEmpty(condition.EntityName))
                {
                    filter.Conditions.RemoveAt(i);
                    changed = true;
                }
            }

            for (int i = filter.Filters.Count - 1; i >= 0; i--)
            {
                var child = filter.Filters[i];
                if (RemoveRootStateConditions(child))
                {
                    changed = true;
                    if (!HasPredicates(child))
                    {
                        filter.Filters.RemoveAt(i);
                    }
                }
            }
            return changed;
        }

        private static bool RemoveRootStateConditions(XElement filter, string rootAlias)
        {
            var removed = filter.Elements("condition")
                .Where(condition => (string)condition.Attribute("attribute") == StateCode &&
                    (condition.Attribute("entityname") == null ||
                     (string)condition.Attribute("entityname") == rootAlias))
                .ToList();
            removed.ForEach(condition => condition.Remove());

            bool changed = removed.Count > 0;
            foreach (var child in filter.Elements("filter").ToList())
            {
                if (RemoveRootStateConditions(child, rootAlias))
                {
                    changed = true;
                    if (!child.HasElements)
                    {
                        child.Remove();
                    }
                }
            }
            return changed;
        }
    }
}
