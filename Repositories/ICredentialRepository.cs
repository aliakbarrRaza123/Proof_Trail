using ProofTrail.ViewModels;
namespace ProofTrail.Repositories;
public interface ICredentialRepository
{
    Task<List<CredentialListItem>> GetForIssuerAsync(string issuerUserId, string? search = null, int page = 1);
    Task<int> CountForIssuerAsync(string issuerUserId, string? search = null);
    Task<List<CredentialListItem>> GetForHolderAsync(string holderUserId);
}
