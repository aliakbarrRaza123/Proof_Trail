using Dapper;
using ProofTrail.Data;
using ProofTrail.Models;

namespace ProofTrail.Repositories;

public class InstitutionRepository(SqlDatabase database, EntityMap<Institution> map)
    : Repository<Institution>(database, map), IInstitutionRepository
{
    public async Task<Institution?> GetByUserAsync(string userId) =>
        await (await Database.OpenAsync()).QuerySingleOrDefaultAsync<Institution>(
            "SELECT * FROM dbo.Institutions WHERE UserId = @userId", new { userId }, Database.Transaction);

    public async Task<bool> RegistrationExistsAsync(string registrationNumber) =>
        await (await Database.OpenAsync()).ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.Institutions WHERE RegistrationNumber = @registrationNumber",
            new { registrationNumber }, Database.Transaction) > 0;

    public override async Task<List<Institution>> GetAllAsync()
    {
        var connection = await Database.OpenAsync();
        var institutions = await connection.QueryAsync<Institution, ApplicationUser, Institution>("""
            SELECT i.*, u.Id, u.Email FROM dbo.Institutions i
            JOIN dbo.AspNetUsers u ON u.Id = i.UserId ORDER BY i.AppliedAt DESC
            """, (institution, user) => { institution.User = user; return institution; }, transaction: Database.Transaction, splitOn: "Id");
        return institutions.ToList();
    }

    public async Task<bool> UpdateWebsiteAsync(string userId, string website) =>
        await (await Database.OpenAsync()).ExecuteAsync("""
            UPDATE dbo.Institutions SET OfficialWebsite = @website
            WHERE UserId = @userId
            """, new { userId, website }, Database.Transaction) == 1;

    public async Task<bool> DecideAsync(int id, ApprovalStatus status) =>
        await (await Database.OpenAsync()).ExecuteAsync("""
            UPDATE dbo.Institutions SET Status = @status
            WHERE Id = @id AND Status = @pending
            """, new { id, status, pending = ApprovalStatus.Pending }, Database.Transaction) == 1;
}
