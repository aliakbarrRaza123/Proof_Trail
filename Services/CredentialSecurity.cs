using System.Diagnostics;
using System.Security.Cryptography;
using Dapper;
using ProofTrail.Data;
using ProofTrail.Models;
namespace ProofTrail.Services;

public interface ICredentialVerificationService { Task<VerificationResult> VerifyAsync(string token,CancellationToken ct=default); }
public sealed class CredentialSecurity(SqlDatabase db, ISigningKeyProvider signing, IAuditLogger audit) : ICredentialVerificationService
{
    public const string SelectCredential = "SELECT c.*, i.UserId AS IssuerUserId FROM dbo.IssuedCredentials c JOIN dbo.Institutions i ON i.Id=c.InstitutionId ";
    // A different platform key makes existing version 3 signatures unverifiable.
    public async Task EnsureSigningKeyMatchesDatabaseAsync()
    {
        var existing=await (await db.OpenAsync()).QueryAsync<Guid?>(
            "SELECT DISTINCT SigningKeyId FROM dbo.IssuedCredentials WHERE PayloadVersion=3",transaction:db.Transaction);
        if(existing.Any(key=>key!=signing.KeyId))
            throw new InvalidOperationException("Signing key does not match existing credentials. Restore the original platform private key. Do not generate a replacement.");
    }
    public async Task LockAsync()
    {
        if (db.Transaction == null) throw new InvalidOperationException("Ledger changes require a transaction.");
        await (await db.OpenAsync()).ExecuteAsync("""
            DECLARE @r int;
            EXEC @r=sys.sp_getapplock @Resource='ProofTrail:Ledger', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=30000;
            IF @r < 0 THROW 50002, 'Ledger is busy. Please retry.', 1;
            """, transaction: db.Transaction);
    }
    public async Task SignAsync(SignedCredential c)
    {
        c.SigningKeyId=signing.KeyId;
        c.PayloadVersion=3;
        var payload=CredentialCryptography.Payload(c);
        c.PayloadHash=CredentialCryptography.Hash(payload);
        c.Signature=signing.Sign(payload);
        await (await db.OpenAsync()).ExecuteAsync("""
            UPDATE dbo.IssuedCredentials SET PublicToken=@PublicToken,CredentialType=@CredentialType,IssueDate=@IssueDate,
            HolderNameSnapshot=@HolderNameSnapshot,RegistrationSnapshot=@RegistrationSnapshot,InstitutionNameSnapshot=@InstitutionNameSnapshot,
            PayloadVersion=@PayloadVersion,PayloadHash=@PayloadHash,Signature=@Signature,SigningKeyId=@SigningKeyId WHERE Id=@Id
            """,c,db.Transaction);
    }
    public async Task AppendAsync(SignedCredential c, string eventType, string actor)
    {
        await LockAsync(); var con=await db.OpenAsync();
        var last=await con.QuerySingleOrDefaultAsync<LedgerEntry>("SELECT TOP(1) * FROM dbo.LedgerEntries ORDER BY Sequence DESC", transaction:db.Transaction);
        var e=new LedgerEntry { HashVersion=2,Sequence=(last?.Sequence ?? 0)+1,CredentialId=c.Id,EventType=eventType,PayloadHash=CredentialCryptography.EventHash(c,eventType,2),
            PreviousHash=last?.EntryHash ?? new string('0',64),CreatedAt=DateTime.UtcNow,ActorUserId=actor };
        e.EntryHash=CredentialCryptography.EntryHash(e);
        var insert=new DynamicParameters(e);
        insert.Add("CreatedAt",e.CreatedAt,System.Data.DbType.DateTime2);
        await con.ExecuteAsync("""
            INSERT dbo.LedgerEntries(HashVersion,Sequence,CredentialId,EventType,PayloadHash,PreviousHash,EntryHash,CreatedAt,ActorUserId)
            VALUES(@HashVersion,@Sequence,@CredentialId,@EventType,@PayloadHash,@PreviousHash,@EntryHash,@CreatedAt,@ActorUserId)
            """,insert,db.Transaction);
    }
    public async Task<SignedCredential?> FindAsync(string token,CancellationToken ct=default) => !CredentialCryptography.IsToken(token) ? null :
        await (await db.OpenAsync(ct)).QuerySingleOrDefaultAsync<SignedCredential>(new CommandDefinition(
            SelectCredential+"WHERE c.PublicToken=@token",new {token},db.Transaction,cancellationToken:ct));
    public async Task<VerificationResult> VerifyAsync(string token,CancellationToken ct=default)
    {
        var c=await FindAsync(token,ct);
        if(c==null) return new(VerificationStatus.NotFound,null,null,null);
        var issue=await (await db.OpenAsync()).QuerySingleOrDefaultAsync<LedgerEntry>("SELECT * FROM dbo.LedgerEntries WHERE CredentialId=@Id AND EventType='Issued'",c,db.Transaction);
        var failure=await CheckPayloadAsync(c);
        if(failure!=null) return new(VerificationStatus.Tampered,failure,c,issue?.Sequence);
        var entries=(await (await db.OpenAsync()).QueryAsync<LedgerEntry>("SELECT * FROM dbo.LedgerEntries WHERE CredentialId=@Id ORDER BY Sequence",c,db.Transaction)).ToList();
        if(issue==null || entries.Count==0 || entries[0].EventType!="Issued" ||
            (c.Status==0 && (c.RevokedAt!=null || c.RevokedReason!=null || c.RevokedByUserId!=null)) ||
            (c.Status==1 && (string.IsNullOrWhiteSpace(c.RevokedReason) || c.RevokedByUserId!=entries.Last().ActorUserId)) || entries.Count != (c.Status==1 ? 2 : 1) || c.Status is not (0 or 1) ||
            (c.Status==1 && (c.RevokedAt==null || entries.Last().EventType!="Revoked")))
            return new(VerificationStatus.Tampered,"ChainBroken",c,issue?.Sequence);
        foreach(var e in entries)
        {
            ct.ThrowIfCancellationRequested();
            var prev=e.Sequence==1 ? null : await (await db.OpenAsync()).QuerySingleOrDefaultAsync<LedgerEntry>("SELECT * FROM dbo.LedgerEntries WHERE Sequence=@s",new{s=e.Sequence-1},db.Transaction);
            if(!CredentialCryptography.CheckLink(e,prev?.Sequence??0,prev?.EntryHash??new string('0',64)) ||
                !Matches(e,c) ||
                (prev!=null && !CredentialCryptography.EqualHash(prev.EntryHash,CredentialCryptography.EntryHash(prev))))
                return new(VerificationStatus.Tampered,"ChainBroken",c,issue.Sequence);
        }
        return new(VerificationResult.Decide(true,true,c.Status==1),null,c,issue.Sequence);
    }
    private static bool Matches(LedgerEntry e,SignedCredential c) =>
        (c.PayloadVersion!=3 || e.HashVersion==2) &&
        CredentialCryptography.EqualHash(e.PayloadHash,CredentialCryptography.EventHash(c,e.EventType,e.HashVersion));
    public async Task<string?> CheckPayloadAsync(SignedCredential c)
    {
        if(c.PayloadVersion is not (2 or 3) || !CredentialCryptography.EqualHash(c.PayloadHash,CredentialCryptography.Hash(CredentialCryptography.Payload(c)))) return "HashMismatch";
        if(c.PayloadVersion==3)
            return c.SigningKeyId==signing.KeyId && CredentialCryptography.VerifySignature(c,signing.PublicKeyPem)
                ? null : "SignatureInvalid";
        var key=await (await db.OpenAsync()).QuerySingleOrDefaultAsync<InstitutionKey>("SELECT * FROM dbo.InstitutionKeys WHERE KeyId=@SigningKeyId AND InstitutionId=@InstitutionId",c,db.Transaction);
        if(key==null) return "KeyMissing";
        return CredentialCryptography.VerifySignature(c,key.PublicKeyPem) ? null : "SignatureInvalid";
    }
    public async Task<LedgerAudit> AuditAsync(string actor,CancellationToken ct=default)
    {
        var watch=Stopwatch.StartNew(); var result=new LedgerAudit{RunAt=DateTime.UtcNow};
        await db.BeginAsync();
        try
        {
            await LockAsync(); long sequence=0; var previous=new string('0',64);
            while(true)
            {
                ct.ThrowIfCancellationRequested();
                // Keyset streaming: at most one entry and one credential held in memory.
                var e=await (await db.OpenAsync()).QuerySingleOrDefaultAsync<LedgerEntry>("SELECT TOP(1) * FROM dbo.LedgerEntries WHERE Sequence>@sequence ORDER BY Sequence",new{sequence},db.Transaction);
                if(e==null) break;
                result.EntriesChecked++;
                var c=await (await db.OpenAsync()).QuerySingleOrDefaultAsync<SignedCredential>(SelectCredential+"WHERE c.Id=@CredentialId",e,db.Transaction);
                string? failure=null;
                if(!CredentialCryptography.CheckLink(e,sequence,previous)) failure="ChainBroken";
                else if(c==null || !Matches(e,c)) failure="HashMismatch";
                else if(e.EventType=="Issued")
                {
                    failure=await CheckPayloadAsync(c);
                    if(c.Status is not (0 or 1) || (c.Status==0 && (c.RevokedAt!=null || c.RevokedReason!=null || c.RevokedByUserId!=null)))
                        failure="Invalid status";
                    if(c.Status==1 && !await (await db.OpenAsync(ct)).ExecuteScalarAsync<bool>(
                        "SELECT COUNT(*) FROM dbo.LedgerEntries WHERE CredentialId=@Id AND EventType='Revoked' AND Sequence>@seq",
                        new{c.Id,seq=e.Sequence},db.Transaction)) failure="Missing revocation";
                }
                else if(c.Status!=1 || c.RevokedAt==null || string.IsNullOrWhiteSpace(c.RevokedReason) ||
                    c.RevokedByUserId!=e.ActorUserId || !await (await db.OpenAsync(ct)).ExecuteScalarAsync<bool>(
                        "SELECT COUNT(*) FROM dbo.LedgerEntries WHERE CredentialId=@Id AND EventType='Issued' AND Sequence<@seq",
                        new{c.Id,seq=e.Sequence},db.Transaction)) failure="Invalid revocation";
                if(failure!=null) { result.Status="Broken"; result.FirstBrokenSequence=Math.Min(sequence+1,e.Sequence); result.FailureReason=failure; break; }
                previous=e.EntryHash; sequence=e.Sequence;
            }
            if(result.Status=="Intact")
            {
                var missing=await (await db.OpenAsync()).ExecuteScalarAsync<int>("""
                    SELECT COUNT(*) FROM dbo.IssuedCredentials c WHERE NOT EXISTS
                    (SELECT 1 FROM dbo.LedgerEntries e WHERE e.CredentialId=c.Id AND e.EventType='Issued')
                    """,transaction:db.Transaction);
                if(missing>0) { result.Status="Broken"; result.FirstBrokenSequence=sequence+1; result.FailureReason="Credential missing issuance entry"; }
            }
            result.DurationMs=watch.ElapsedMilliseconds;
            await (await db.OpenAsync()).ExecuteAsync("""
                INSERT dbo.LedgerAudits(RunAt,RunByUserId,EntriesChecked,Status,FirstBrokenSequence,FailureReason,DurationMs)
                VALUES(@RunAt,@actor,@EntriesChecked,@Status,@FirstBrokenSequence,@FailureReason,@DurationMs)
                """,new{result.RunAt,actor,result.EntriesChecked,result.Status,result.FirstBrokenSequence,result.FailureReason,result.DurationMs},db.Transaction);
            await audit.WriteAsync("LedgerAudit","Ledger",details:new{result.Status,result.EntriesChecked,result.FirstBrokenSequence},outcome:result.Status=="Intact"?"Success":"Failed");
            await db.CommitAsync(); return result;
        }
        finally { await db.RollbackAsync(); }
    }
}
