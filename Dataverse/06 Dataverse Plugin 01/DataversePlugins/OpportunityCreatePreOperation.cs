using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace DataversePlugins
{
    public sealed class OpportunityCreatePreOperation : IPlugin
    {
        private const string CreateMessage = "Create";
        private const int PreOperationStage = 20;

        private const string OpportunityEntityName = "opportunity";
        private const string AccountEntityName = "account";

        private const string ParentAccountAttribute = "parentaccountid";
        private const string CustomerAttribute = "customerid";
        private const string AccountStatusAttribute = "dls_accountstatus";
        private const int AccountStatusSuspended = 776940000;

        private const string StateCodeAttribute = "statecode";
        private const int OpportunityStateWon = 1;
        private const string ActualCloseDateAttribute = "actualclosedate";

        private const string RatingAttribute = "opportunityratingcode";
        private const int RatingHot = 1;

        public void Execute(IServiceProvider serviceProvider)
        {
            if (serviceProvider == null)
            {
                throw new ArgumentNullException(nameof(serviceProvider));
            }

            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            tracingService.Trace(
                   "SamplePlugin executed. Message: {0}, Table: {1}, Stage: {2}, CorrelationId: {3}",
                   context.MessageName,
                   context.PrimaryEntityName,
                   context.Stage,
                   context.CorrelationId);
            var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = factory.CreateOrganizationService(context.UserId);
            if (!IsOpportunityCreatePreOperation(context))
            {
                tracingService.Trace("Not an opportunity create pre-operation.");
                return;
            }

            if (!context.InputParameters.Contains("Target") || !(context.InputParameters["Target"] is Entity opportunity))
            {
                tracingService.Trace("Target opportunity is missing.");
                return;
            }


            var accountRef = GetAccountReference(opportunity);
            if (accountRef == null)
            {
                tracingService.Trace("Opportunity has no related account. parentaccountid and customerid are empty.");
                return;
            }

            tracingService.Trace($"Related account {0}.", accountRef.Id);

            var account = service.Retrieve(
                AccountEntityName,
                accountRef.Id,
                new ColumnSet(AccountStatusAttribute));

            var status = account.GetAttributeValue<OptionSetValue>(AccountStatusAttribute);
            if (status != null && status.Value == AccountStatusSuspended)
            {
                tracingService.Trace("Account {0} is suspended. Blocking opportunity create.", accountRef.Id);
                throw new InvalidPluginExecutionException(
                    "This operation is not allowed because the related account is suspended.");
            }

            if (HasWonOpportunityInLastThreeMonths(service, accountRef.Id))
            {
                opportunity[RatingAttribute] = new OptionSetValue(RatingHot);
                tracingService.Trace("Account has a won opportunity in the last 3 months. Set Rating to Hot.");
            }

        }

        private static bool IsOpportunityCreatePreOperation(IPluginExecutionContext context)
        {
            return string.Equals(context.MessageName, CreateMessage, StringComparison.OrdinalIgnoreCase)
                && string.Equals(context.PrimaryEntityName, OpportunityEntityName, StringComparison.OrdinalIgnoreCase)
                && context.Stage == PreOperationStage;
        }

        private static EntityReference GetAccountReference(Entity opportunity)
        {
            var parentAccount = opportunity.GetAttributeValue<EntityReference>(ParentAccountAttribute);
            if (parentAccount != null
                && string.Equals(parentAccount.LogicalName, AccountEntityName, StringComparison.OrdinalIgnoreCase))
            {
                return parentAccount;
            }

            var customer = opportunity.GetAttributeValue<EntityReference>(CustomerAttribute);
            if (customer != null
                && string.Equals(customer.LogicalName, AccountEntityName, StringComparison.OrdinalIgnoreCase))
            {
                return customer;
            }

            return null;
        }

        private static bool HasWonOpportunityInLastThreeMonths(IOrganizationService service, Guid accountId)
        {
            var since = DateTime.UtcNow.AddMonths(-3);

            var accountMatch = new FilterExpression(LogicalOperator.Or);
            accountMatch.AddCondition(ParentAccountAttribute, ConditionOperator.Equal, accountId);
            accountMatch.AddCondition(CustomerAttribute, ConditionOperator.Equal, accountId);

            var query = new QueryExpression(OpportunityEntityName)
            {
                ColumnSet = new ColumnSet(false),
                TopCount = 1
            };
            query.Criteria.AddCondition(StateCodeAttribute, ConditionOperator.Equal, OpportunityStateWon);
            query.Criteria.AddCondition(ActualCloseDateAttribute, ConditionOperator.OnOrAfter, since);
            query.Criteria.AddFilter(accountMatch);

            return service.RetrieveMultiple(query).Entities.Count > 0;
        }
    }
}
