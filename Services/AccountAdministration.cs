using Microsoft.AspNetCore.Identity;
using ProofTrail.Data;
using ProofTrail.Models;
namespace ProofTrail.Services;
public sealed class AccountAdministration(SqlDatabase db,UserManager<ApplicationUser> users,IAuditLogger audit)
{
    public async Task<bool> UnlockAsync(string id)
    {
        await db.BeginAsync();
        try
        {
            var user=await users.FindByIdAsync(id);
            if(user==null || !await users.IsLockedOutAsync(user)) return false;
            if(!(await users.ResetAccessFailedCountAsync(user)).Succeeded ||
               !(await users.SetLockoutEndDateAsync(user,null)).Succeeded) return false;
            await audit.WriteAsync("AccountUnlocked","User",id);
            await db.CommitAsync();
            return true;
        }
        finally { await db.RollbackAsync(); }
    }
}
