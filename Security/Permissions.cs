global using ProofTrail.Security;
using System.Security.Claims;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using ProofTrail.Data;
using ProofTrail.Models;
using ProofTrail.Repositories;

namespace ProofTrail.Security;
public static class Permissions
{
    public const string Type="permission", Issue="credentials.issue", Bulk="credentials.bulk_issue",
        Revoke="credentials.revoke", View="credentials.view_own", Download="credentials.download",
        Manage="institutions.manage_own", Approve="institutions.approve", Users="users.manage",
        Ledger="ledger.audit", Logs="auditlog.view", Browse="credentials.view_all";
    public static readonly Dictionary<string,string[]> Defaults = new()
    {
        [Roles.Admin]=[Approve,Users,Ledger,Logs,Browse,Download],
        [Roles.Issuer]=[View,Download,Manage,Issue,Bulk,Revoke],
        [Roles.Holder]=[View,Download]
    };
    public static readonly string[] All=Defaults.Values.SelectMany(x=>x).Distinct().ToArray();
}
public sealed class HasPermissionAttribute : AuthorizeAttribute
{
    public HasPermissionAttribute(string name) => Policy=name;
}
public record PermissionRequirement(string Name) : IAuthorizationRequirement;
public record InstitutionScopeRequirement(bool Approved=false) : IAuthorizationRequirement;

public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
{
    public override Task<AuthorizationPolicy?> GetPolicyAsync(string name) =>
        Permissions.All.Contains(name)
        ? Task.FromResult<AuthorizationPolicy?>(new AuthorizationPolicyBuilder().RequireAuthenticatedUser()
            .AddRequirements(new PermissionRequirement(name)).Build())
        : base.GetPolicyAsync(name);
}

public interface IGrants
{
    Task<bool> AllowsAsync(string id, string permission, CancellationToken ct);
    Task<Institution?> InstitutionAsync(string id);
}
public sealed class Grants(SqlDatabase db, RoleManager<IdentityRole> roles, IMemoryCache cache,
    IInstitutionRepository institutions) : IGrants
{
    public Task<Institution?> InstitutionAsync(string id) => institutions.GetByUserAsync(id);
    public async Task<bool> AllowsAsync(string id,string permission,CancellationToken ct)
    {
        // Re-read membership and stamps so a committed edit invalidates every server's cache.
        var membership=await (await db.OpenAsync(ct)).QueryAsync<IdentityRole>(new CommandDefinition("""
            SELECT r.* FROM dbo.AspNetRoles r JOIN dbo.AspNetUserRoles ur ON ur.RoleId=r.Id WHERE ur.UserId=@id
            """,new{id},db.Transaction,cancellationToken:ct));
        foreach(var role in membership)
        {
            var values=await cache.GetOrCreateAsync((role.Id,role.ConcurrencyStamp),async entry=>{
                entry.AbsoluteExpirationRelativeToNow=TimeSpan.FromSeconds(30);
                return (await roles.GetClaimsAsync(role)).Where(c=>c.Type==Permissions.Type).Select(c=>c.Value).ToHashSet();
            });
            if(values!.Contains(permission)) return true;
        }
        return false;
    }
}
public sealed class PermissionAuthorizationHandler(IGrants grants) : AuthorizationHandler<PermissionRequirement>
{
    public const string ApprovalMessage="Your institution needs Admin approval before issuing or revoking credentials.";
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,PermissionRequirement requirement)
    {
        if(context.User.Identity?.IsAuthenticated!=true || context.User.FindFirstValue(ClaimTypes.NameIdentifier) is not {} id) return;
        if(!await grants.AllowsAsync(id,requirement.Name,(context.Resource as HttpContext)?.RequestAborted??default)) return;
        if(requirement.Name is Permissions.Issue or Permissions.Bulk or Permissions.Revoke &&
            (await grants.InstitutionAsync(id))?.Status!=ApprovalStatus.Approved)
        {
            context.Fail(new(this,ApprovalMessage));
            return;
        }
        context.Succeed(requirement);
    }
}
public sealed class InstitutionScopeHandler : AuthorizationHandler<InstitutionScopeRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, InstitutionScopeRequirement requirement)
    {
        var u=context.User;
        if(u.Identity?.IsAuthenticated==true && u.FindFirstValue(ClaimTypes.NameIdentifier) is {} id &&
            (context.Resource switch {
                Institution i => u.IsInRole(Roles.Issuer) && i.UserId==id && (!requirement.Approved || i.Status==ApprovalStatus.Approved),
                SignedCredential c => (u.IsInRole(Roles.Issuer) && c.IssuerUserId==id) ||
                    (!requirement.Approved && (u.IsInRole(Roles.Admin) || u.IsInRole(Roles.Holder) && c.HolderUserId==id)),
                _=>false
            })) context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
