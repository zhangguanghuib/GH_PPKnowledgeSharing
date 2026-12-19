using System;
using System.ServiceModel;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace SystemAdminSample
{
    public sealed class IsSystemAdmin : IPlugin
    {
        private static readonly Guid AdminRoleTemplate = new Guid("627090ff-40a3-4053-8790-584edc5be201");

        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            if (!context.InputParameters.TryGetValue("Target", out var value) ||
                !(value is EntityReference user) || user.LogicalName != "systemuser" || user.Id == Guid.Empty)
            {
                throw new InvalidPluginExecutionException("A valid systemuser target is required.");
            }

            var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = factory.CreateOrganizationService(context.UserId);
            try
            {
                // Verify that the caller can read the target before reporting its role membership.
                service.Retrieve("systemuser", user.Id, new ColumnSet("systemuserid"));
                var direct = RoleAssignments("systemuserroles");
                direct.Criteria.AddCondition("systemuserid", ConditionOperator.Equal, user.Id);

                var inherited = RoleAssignments("teamroles");
                var membership = inherited.AddLink("teammembership", "teamid", "teamid");
                membership.LinkCriteria.AddCondition("systemuserid", ConditionOperator.Equal, user.Id);

                context.OutputParameters["HasRole"] =
                    service.RetrieveMultiple(direct).Entities.Count > 0 ||
                    service.RetrieveMultiple(inherited).Entities.Count > 0;
            }
            catch (FaultException<OrganizationServiceFault> ex)
            {
                var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
                tracing.Trace("IsSystemAdmin query failed with Dataverse error 0x{0:X8}.", ex.Detail.ErrorCode);
                throw new InvalidPluginExecutionException("Unable to check the target user's System Administrator role.", ex);
            }
        }

        private static QueryExpression RoleAssignments(string table)
        {
            var query = new QueryExpression(table) { ColumnSet = new ColumnSet("roleid"), TopCount = 1 };
            var role = query.AddLink("role", "roleid", "roleid");
            role.LinkCriteria.AddCondition("roletemplateid", ConditionOperator.Equal, AdminRoleTemplate);
            return query;
        }
    }
}
