using Microsoft.AspNetCore.Authorization;
using Dapper;
using ProofTrail.Data;
using ProofTrail.Models;
using ProofTrail.ViewModels;
namespace ProofTrail.Services;
public sealed class CredentialWorkflow(SqlDatabase db, CredentialSecurity security,
    IAuthorizationService authorization, IHttpContextAccessor http, INotificationService notifications, IAuditLogger audit)
{
    public async Task<List<BulkError>> ValidateAsync(List<IssueCredentialInput> rows)
    {
        var errors=CredentialCsv.ValidateRows(rows,DateTime.UtcNow.Date);
        for(var i=0;i<rows.Count;i++)
        {
            http.HttpContext?.RequestAborted.ThrowIfCancellationRequested();
            var row=rows[i];
            var exists=await (await db.OpenAsync()).ExecuteScalarAsync<int>("""
                SELECT COUNT(*) FROM dbo.AspNetUsers u JOIN dbo.AspNetUserRoles ur ON ur.UserId=u.Id JOIN dbo.AspNetRoles r ON r.Id=ur.RoleId
                WHERE u.NormalizedEmail=@email AND r.NormalizedName='HOLDER'
                """,new{email=row.HolderEmail.Trim().ToUpperInvariant()},db.Transaction);
            if(exists==0) errors.Add(new(i+2,"Holder not registered."));
        }
        return errors;
    }
    public async Task<BulkResult> IssueAsync(string issuer,List<IssueCredentialInput> rows,bool bulk=false)
    {
        var recipients=new List<string>();
        await db.BeginAsync();
        try
        {
            await security.LockAsync();
            var institution=await (await db.OpenAsync()).QuerySingleOrDefaultAsync<Institution>("SELECT * FROM dbo.Institutions WITH(UPDLOCK,HOLDLOCK) WHERE UserId=@issuer",new{issuer},db.Transaction);
            if(institution==null || !(await authorization.AuthorizeAsync(http.HttpContext!.User,institution,new InstitutionScopeRequirement(true))).Succeeded) return new(0,[new(0,"An approved institution is required.")]);
            var errors=await ValidateAsync(rows);
            if(errors.Count>0)
            {
                await audit.WriteAsync(bulk?"BulkRejected":"IssueRejected","Credential",details:new{count=rows.Count,errors=errors.Count},outcome:"Failed",institutionId:institution.Id);
                await db.CommitAsync(); return new(0,errors);
            }
            foreach(var input in rows)
            {
                http.HttpContext?.RequestAborted.ThrowIfCancellationRequested();
                var holder=await (await db.OpenAsync()).QuerySingleAsync<ApplicationUser>("SELECT * FROM dbo.AspNetUsers WHERE NormalizedEmail=@email",new{email=input.HolderEmail.Trim().ToUpperInvariant()},db.Transaction);
                var c=new SignedCredential{Id=Guid.NewGuid(),PublicToken=CredentialCryptography.NewToken(),DisplayId=CredentialCryptography.NewDisplayId(),InstitutionId=institution.Id,HolderUserId=holder.Id,
                    Title=CredentialCryptography.Normalize(input.Title),CredentialType=input.CredentialType,Program=CredentialCryptography.Normalize(input.Program),Grade=CredentialCryptography.Normalize(input.Grade),
                    IssueDate=input.IssueDate.Date,IssuedAt=DateTime.UtcNow,HolderNameSnapshot=holder.FullName,RegistrationSnapshot=institution.RegistrationNumber,InstitutionNameSnapshot=institution.Name};
                var insert=new DynamicParameters(c);
                insert.Add("IssuedAt",c.IssuedAt,System.Data.DbType.DateTime2);
                await (await db.OpenAsync()).ExecuteAsync("""
                    INSERT dbo.IssuedCredentials(Id,PublicToken,DisplayId,InstitutionId,HolderUserId,Title,CredentialType,Program,Grade,IssueDate,IssuedAt)
                    VALUES(@Id,@PublicToken,@DisplayId,@InstitutionId,@HolderUserId,@Title,@CredentialType,@Program,@Grade,@IssueDate,@IssuedAt)
                    """,insert,db.Transaction);
                await security.SignAsync(c); await security.AppendAsync(c,"Issued",issuer);
                await audit.WriteAsync("CredentialIssued","Credential",c.Id.ToString(),institutionId:c.InstitutionId);
                recipients.Add(holder.Id);
            }
            foreach(var recipient in recipients.Distinct()) await notifications.QueueAsync(recipient,"New credentials issued",$"{institution.Name} issued {recipients.Count(x=>x==recipient)} credential(s) to you.","/Holder/Index");
            if(bulk)
            {
                await notifications.QueueAsync(issuer,"Import complete",$"{rows.Count} credentials issued successfully.","/Issuer/Index");
                await audit.WriteAsync("BulkImported","Institution",institution.Id.ToString(),$"{rows.Count} credentials issued."); recipients.Add(issuer);
            }
            await db.CommitAsync();
        }
        finally { await db.RollbackAsync(); }
        await notifications.PublishAsync(recipients); return new(rows.Count,[]);
    }
    public async Task<string> RevokeAsync(string token,string issuer,string reason)
    {
        if(string.IsNullOrWhiteSpace(reason) || reason.Trim().Length>300) return "InvalidReason";
        string recipient;
        await db.BeginAsync();
        try
        {
            await security.LockAsync(); var c=await security.FindAsync(token);
            if(c==null || c.IssuerUserId!=issuer) return "NotFound";
            var institution=await (await db.OpenAsync()).QuerySingleAsync<Institution>(
                "SELECT * FROM dbo.Institutions WITH(UPDLOCK,HOLDLOCK) WHERE Id=@InstitutionId",c,db.Transaction);
            if(!(await authorization.AuthorizeAsync(http.HttpContext!.User,institution,new InstitutionScopeRequirement(true))).Succeeded)
                return "Unapproved";
            if(c.Status==1) return "Conflict";
            if((await security.VerifyAsync(token)).Status!=VerificationStatus.Valid) return "Tampered";
            await (await db.OpenAsync()).ExecuteAsync("UPDATE dbo.IssuedCredentials SET Status=1,RevokedAt=SYSUTCDATETIME(),RevokedReason=@reason,RevokedByUserId=@issuer WHERE Id=@Id AND Status=0",new{c.Id,reason=reason.Trim(),issuer},db.Transaction);
            c=(await security.FindAsync(token))!;
            await security.AppendAsync(c,"Revoked",issuer); recipient=c.HolderUserId;
            await notifications.QueueAsync(recipient,"Credential revoked",$"{c.InstitutionNameSnapshot} revoked {c.Title}.","/Holder/Index");
            await audit.WriteAsync("CredentialRevoked","Credential",c.Id.ToString(),institutionId:c.InstitutionId);
            await db.CommitAsync();
        }
        finally { await db.RollbackAsync(); }
        await notifications.PublishAsync([recipient]); return "Revoked";
    }
}
