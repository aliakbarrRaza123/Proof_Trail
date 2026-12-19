using System.Security.Claims;
using Dapper;
using Microsoft.AspNetCore.Identity;
using ProofTrail.Models;
using ProofTrail.Services;
namespace ProofTrail.Data;

public sealed class PermissionSeeder(SqlDatabase db,RoleManager<IdentityRole> roles,UserManager<ApplicationUser> users,
    IConfiguration config,IAuditLogger audit)
{
    public async Task InitializeAsync(CancellationToken ct)
    {
        await db.BeginAsync();
        try
        {
            await LockAsync(ct);
            foreach(var (name,defaults) in Permissions.Defaults)
            {
                if(!await roles.RoleExistsAsync(name)) Check(await roles.CreateAsync(new(name)));
                var role=(await roles.FindByNameAsync(name))!;
                var con=await db.OpenAsync(ct);
                if(await con.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.PermissionSeeds WHERE RoleId=@Id",role,db.Transaction)>0) continue;
                await ApplyAsync(role,defaults.Union(await ReadAsync(role)).ToArray());
                await con.ExecuteAsync("INSERT dbo.PermissionSeeds VALUES(@Id)",role,db.Transaction);
            }
            if((await users.GetUsersInRoleAsync(Roles.Admin)).Count==0)
            {
                var email=config["Admin:Email"]?.Trim();
                if(string.IsNullOrEmpty(email) || string.IsNullOrWhiteSpace(config["Admin:Password"]))
                    throw new InvalidOperationException("Configure Admin:Email and Admin:Password for first startup.");
                var user=new ApplicationUser{FullName="Administrator",Email=email,UserName=email,EmailConfirmed=true};
                Check(await users.CreateAsync(user,config["Admin:Password"]!));
                Check(await users.AddToRoleAsync(user,Roles.Admin));
                await audit.WriteAsync("AdminCreated","User",user.Id);
            }
            await db.CommitAsync();
        }
        finally { await db.RollbackAsync(); }
    }
    private async Task LockAsync(CancellationToken ct) =>
        await (await db.OpenAsync(ct)).ExecuteAsync(new CommandDefinition("""
            DECLARE @r int;
            EXEC @r=sys.sp_getapplock @Resource='ProofTrail:Permissions',@LockMode='Exclusive',@LockOwner='Transaction';
            IF @r<0 THROW 50004,'Permission lock unavailable',1;
            """,transaction:db.Transaction,cancellationToken:ct));
    private async Task<string[]> ReadAsync(IdentityRole role) =>
        (await roles.GetClaimsAsync(role)).Where(c=>c.Type==Permissions.Type).Select(c=>c.Value).ToArray();
    public async Task<Dictionary<string,string[]>> ListAsync()
    {
        var model=new Dictionary<string,string[]>();
        foreach(var name in Permissions.Defaults.Keys) model[name]=await ReadAsync((await roles.FindByNameAsync(name))!);
        return model;
    }
    public async Task SaveAsync(string name,string[] values,CancellationToken ct)
    {
        await db.BeginAsync();
        try
        {
            await LockAsync(ct);
            await ApplyAsync((await roles.FindByNameAsync(name))!,values);
            await db.CommitAsync();
        }
        finally { await db.RollbackAsync(); }
    }
    private async Task ApplyAsync(IdentityRole role,string[] values)
    {
        var current=await ReadAsync(role);
        foreach(var value in Permissions.All)
        {
            bool grant=values.Contains(value);
            if(grant==current.Contains(value)) continue;
            var claim=new Claim(Permissions.Type,value);
            Check(grant ? await roles.AddClaimAsync(role,claim) : await roles.RemoveClaimAsync(role,claim));
            await audit.WriteAsync(grant?"PermissionGranted":"PermissionRemoved","Role",role.Name,value);
        }
    }
    private static void Check(IdentityResult result)
    {
        if(!result.Succeeded) throw new InvalidOperationException(string.Join(", ",result.Errors.Select(e=>e.Code)));
    }
}
