using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Dapper;
using ProofTrail.Data;
using ProofTrail.Models;
namespace ProofTrail.Services;

public interface IAuditLogger
{
    Task WriteAsync(string action,string entityType,string? entityId=null,object? details=null,
        string? actorEmail=null,string outcome="Success",int? institutionId=null,string? actorId=null,string? role=null);
    Task<long?> VerifyAuditChainAsync(CancellationToken ct=default);
}
public sealed class AuditLogger(SqlDatabase db,IHttpContextAccessor context) : IAuditLogger
{
    public static string Compute(AuditLog row)
    {
        var canonical=JsonSerializer.Serialize(new {
            row.Id, TimestampUtc=row.TimestampUtc.Ticks,row.ActorUserId,row.ActorRole,row.ActorEmail,
            row.Action,row.EntityType,row.EntityId,row.InstitutionId,row.IpAddress,row.Details,row.Outcome
        });
        return CredentialCryptography.Hash(Encoding.UTF8.GetBytes(row.PreviousHash+canonical));
    }
    public async Task WriteAsync(string action,string entityType,string? entityId=null,object? details=null,
        string? actorEmail=null,string outcome="Success",int? institutionId=null,string? actorId=null,string? role=null)
    {
        var http=context.HttpContext;
        var ct=http?.RequestAborted??default;
        bool owns=db.Transaction==null;
        if(owns) await db.BeginAsync();
        try
        {
            var con=await db.OpenAsync(ct);
            var tail=await con.QuerySingleOrDefaultAsync<AuditLog>(new CommandDefinition("""
                DECLARE @r int;
                EXEC @r=sys.sp_getapplock @Resource='ProofTrail:Audit',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=20000;
                IF @r<0 THROW 50005,'Audit log is busy.',1;
                SELECT TOP (1) Id,Hash FROM dbo.AuditLogs ORDER BY Id DESC;
                """,transaction:db.Transaction,cancellationToken:ct));
            var row=new AuditLog{
                Id=(tail?.Id??0)+1,PreviousHash=tail?.Hash??new string('0',64),
                TimestampUtc=DateTime.UtcNow,ActorUserId=actorId??http?.User.FindFirstValue(ClaimTypes.NameIdentifier),
                ActorEmail=actorEmail??http?.User.Identity?.Name,ActorRole=role??http?.User.FindFirstValue(ClaimTypes.Role),
                Action=action,EntityType=entityType,EntityId=entityId,Outcome=outcome,
                InstitutionId=institutionId??(entityType=="Institution" && int.TryParse(entityId,out var id)?id:null),
                IpAddress=http?.Connection.RemoteIpAddress?.ToString(),
                Details=JsonSerializer.Serialize(new{data=details})
            };
            row.Hash=Compute(row);
            var args=new DynamicParameters(row);
            args.Add("TimestampUtc",row.TimestampUtc,System.Data.DbType.DateTime2);
            await con.ExecuteAsync(new CommandDefinition("""
                INSERT dbo.AuditLogs(Id,TimestampUtc,ActorUserId,ActorRole,ActorEmail,Action,EntityType,
                    EntityId,InstitutionId,IpAddress,Details,Outcome,PreviousHash,Hash)
                VALUES(@Id,@TimestampUtc,@ActorUserId,@ActorRole,@ActorEmail,@Action,@EntityType,
                    @EntityId,@InstitutionId,@IpAddress,@Details,@Outcome,@PreviousHash,@Hash)
                """,args,db.Transaction,cancellationToken:ct));
            if(owns) await db.CommitAsync();
        }
        finally { if(owns) await db.RollbackAsync(); }
    }
    public static long? VerifyPage(IEnumerable<AuditLog> rows,ref long cursor,ref string previous)
    {
        foreach(var row in rows)
        {
            if(row.Id!=cursor+1 || row.PreviousHash!=previous || row.Hash!=Compute(row)) return cursor+1;
            previous=row.Hash;
            cursor=row.Id;
        }
        return null;
    }

    public async Task<long?> VerifyAuditChainAsync(CancellationToken ct=default)
    {
        var con=await db.OpenAsync(ct);
        long end=await con.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COALESCE(MAX(Id),0) FROM dbo.AuditLogs",transaction:db.Transaction,cancellationToken:ct));
        long cursor=0;
        var previous=new string('0',64);
        while(cursor<end)
        {
            var rows=await con.QueryAsync<AuditLog>(new CommandDefinition("""
                SELECT TOP(256) * FROM dbo.AuditLogs WHERE Id>@cursor AND Id<=@end ORDER BY Id
                """,new{cursor,end},db.Transaction,cancellationToken:ct));
            long start=cursor;
            var broken=VerifyPage(rows,ref cursor,ref previous);
            if(broken!=null) return broken;
            if(cursor==start) return cursor+1;
        }
        return null;
    }
}
