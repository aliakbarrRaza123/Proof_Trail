using Dapper;
using ProofTrail.Data;
using ProofTrail.ViewModels;
namespace ProofTrail.Repositories;
public sealed class CredentialRepository(SqlDatabase db) : ICredentialRepository
{
    public async Task<List<CredentialListItem>> GetForIssuerAsync(string issuerUserId, string? search=null,int page=1) =>
        (await (await db.OpenAsync()).QueryAsync<CredentialListItem>("""
            SELECT c.PublicToken,c.DisplayId,c.Title,c.CredentialType,c.Status,c.RevokedReason,c.IssuedAt,u.FullName AS HolderName
            FROM dbo.IssuedCredentials c JOIN dbo.Institutions i ON i.Id=c.InstitutionId JOIN dbo.AspNetUsers u ON u.Id=c.HolderUserId
            WHERE i.UserId=@issuerUserId AND (@search IS NULL OR CHARINDEX(@search,c.Title)>0 OR CHARINDEX(@search,u.FullName)>0 OR CHARINDEX(@search,c.DisplayId)>0)
            ORDER BY c.IssuedAt DESC,c.Id OFFSET @offset ROWS FETCH NEXT 20 ROWS ONLY
            """, new { issuerUserId, search=string.IsNullOrWhiteSpace(search)?null:search.Trim(),offset=(Math.Clamp(page,1,100000)-1)*20 },db.Transaction)).ToList();
    public async Task<int> CountForIssuerAsync(string issuerUserId,string? search=null) =>
        await (await db.OpenAsync()).ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.IssuedCredentials c JOIN dbo.Institutions i ON i.Id=c.InstitutionId JOIN dbo.AspNetUsers u ON u.Id=c.HolderUserId
            WHERE i.UserId=@issuerUserId AND (@search IS NULL OR CHARINDEX(@search,c.Title)>0 OR CHARINDEX(@search,u.FullName)>0 OR CHARINDEX(@search,c.DisplayId)>0)
            """,new{issuerUserId,search=string.IsNullOrWhiteSpace(search)?null:search.Trim()},db.Transaction);
    public async Task<List<CredentialListItem>> GetForHolderAsync(string holderUserId) =>
        (await (await db.OpenAsync()).QueryAsync<CredentialListItem>("""
            SELECT c.PublicToken,c.DisplayId,c.Title,c.CredentialType,c.Status,c.RevokedReason,c.IssuedAt,i.Name AS InstitutionName
            FROM dbo.IssuedCredentials c JOIN dbo.Institutions i ON i.Id=c.InstitutionId
            WHERE c.HolderUserId=@holderUserId ORDER BY c.IssuedAt DESC,c.Id
            """,new{holderUserId},db.Transaction)).ToList();
}
