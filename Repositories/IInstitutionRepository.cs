using ProofTrail.Models;

namespace ProofTrail.Repositories;

public interface IInstitutionRepository : IRepository<Institution>
{
    Task<Institution?> GetByUserAsync(string userId);
    Task<bool> RegistrationExistsAsync(string registrationNumber);
    Task<bool> UpdateWebsiteAsync(string userId, string website);
    Task<bool> DecideAsync(int id, ApprovalStatus status);
}
