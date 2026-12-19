using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using ProofTrail.Services;
namespace ProofTrail.Middleware;
public sealed class AuthorizationAudit : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler fallback=new();
    public async Task HandleAsync(RequestDelegate next,HttpContext context,AuthorizationPolicy policy,PolicyAuthorizationResult result)
    {
        if(result.Forbidden || result.Challenged)
        {
            var failed=result.AuthorizationFailure?.FailedRequirements.ToArray();
            var requirements=(failed is {Length:>0}?failed:policy.Requirements).Select(r=>r switch{
                PermissionRequirement p=>p.Name,
                RolesAuthorizationRequirement roles=>"Roles="+string.Join(",",roles.AllowedRoles),
                _=>r.GetType().Name
            }).ToArray();
            await context.RequestServices.GetRequiredService<IAuditLogger>().WriteAsync(
                result.Forbidden?"Forbidden":"Challenge","Endpoint",details:new{
                    path=RequestSecurity.SafePath(context),requirements,
                    reasons=result.AuthorizationFailure?.FailureReasons.Select(x=>x.Message)
                },outcome:"Denied");
        }
        await fallback.HandleAsync(next,context,policy,result);
    }
}
