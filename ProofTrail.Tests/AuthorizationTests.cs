using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using ProofTrail.Models;
using ProofTrail.Security;
using Xunit;
namespace ProofTrail.Tests;
public class AuthorizationTests
{
    private sealed class Fake(bool allowed,ApprovalStatus status) : IGrants
    {
        public Task<bool> AllowsAsync(string id,string permission,CancellationToken ct)=>Task.FromResult(allowed);
        public Task<Institution?> InstitutionAsync(string id)=>Task.FromResult<Institution?>(new(){UserId=id,Status=status});
    }
    private static ClaimsPrincipal Actor(string role)=>new(new ClaimsIdentity(new Claim[]{
        new(ClaimTypes.NameIdentifier,"me"),new(ClaimTypes.Role,role),new(Permissions.Type,Permissions.Issue)},"test"));
    [Theory]
    [InlineData(true,ApprovalStatus.Approved,true)]
    [InlineData(false,ApprovalStatus.Approved,false)]
    [InlineData(true,ApprovalStatus.Pending,false)]
    [InlineData(true,ApprovalStatus.Rejected,false)]
    public async Task PermissionAndApproval(bool allowed,ApprovalStatus status,bool expected)
    {
        foreach(var name in new[]{Permissions.Issue,Permissions.Bulk,Permissions.Revoke})
        {
            var ctx=new AuthorizationHandlerContext([new PermissionRequirement(name)],Actor(Roles.Issuer),null);
            await new PermissionAuthorizationHandler(new Fake(allowed,status)).HandleAsync(ctx);
            Assert.Equal(expected,ctx.HasSucceeded);
        }
    }
    [Theory]
    [InlineData(Roles.Issuer,"me","other",true)]
    [InlineData(Roles.Issuer,"other","me",false)]
    [InlineData(Roles.Holder,"other","me",true)]
    [InlineData(Roles.Holder,"me","other",false)]
    public async Task Ownership(string role,string issuer,string holder,bool expected)
    {
        var resource=new SignedCredential{IssuerUserId=issuer,HolderUserId=holder};
        var ctx=new AuthorizationHandlerContext([new InstitutionScopeRequirement()],Actor(role),resource);
        await new InstitutionScopeHandler().HandleAsync(ctx);
        Assert.Equal(expected,ctx.HasSucceeded);
    }
}
