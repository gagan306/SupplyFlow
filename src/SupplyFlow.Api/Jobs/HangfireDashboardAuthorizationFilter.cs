using Hangfire.Dashboard;
using SupplyFlow.BuildingBlocks.Domain.Security;

namespace SupplyFlow.Api.Jobs;

public sealed class HangfireDashboardAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var httpContext = context.GetHttpContext();
        return httpContext.User.Identity?.IsAuthenticated == true &&
               (httpContext.User.IsInRole(RoleNames.PlatformAdmin) ||
                httpContext.User.IsInRole(RoleNames.OrganizationAdmin));
    }
}
