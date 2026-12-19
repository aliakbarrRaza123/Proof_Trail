using System.ComponentModel.DataAnnotations;
using ProofTrail.Models;
namespace ProofTrail.ViewModels;
public class AdminViewModel
{
    public List<Institution> Institutions { get; set; } = [];
    public int UserCount { get; set; }
    public int HolderCount { get; set; }
    public int NewTodayCount { get; set; }
}

public class AdminUserRow
{
    public string Id { get; set; } = "";
    public DateTimeOffset? LockoutEnd { get; set; }
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
    public string? RoleNames { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class UserCounts
{
    public int Total { get; set; }
    public int Holders { get; set; }
    public int NewToday { get; set; }
}

public class EditInstitutionInput
{
    [Required]
    [StringLength(256)]
    [Display(Name = "Official website")]
    public string? OfficialWebsite { get; set; }
}

public class IssueCredentialInput
{
    [Required, RegularExpression("^(Degree|Transcript|Certificate|Course)$")]
    public string CredentialType { get; set; } = "Certificate";
    [StringLength(160)] public string? Program { get; set; }
    [StringLength(40)] public string? Grade { get; set; }
    [DataType(DataType.Date)] public DateTime IssueDate { get; set; } = DateTime.Today;
    [Required]
    [EmailAddress]
    [StringLength(256)]
    [Display(Name = "Holder email")]
    public string HolderEmail { get; set; } = "";

    [Required]
    [StringLength(160)]
    [Display(Name = "Credential title")]
    public string Title { get; set; } = "";
}

public record IssuerDashboardViewModel(Institution Institution, List<CredentialListItem> Credentials, IssueCredentialInput Issue)
{
    public string? Search { get; init; }
    public int Page { get; init; } = 1;
    public int Total { get; init; }
}
public record HolderDashboardViewModel(ApplicationUser Account, List<CredentialListItem> Credentials);

public class CredentialListItem
{
    public string PublicToken { get; set; } = "";
    public string? DisplayId { get; set; }
    public int Status { get; set; }
    public string? RevokedReason { get; set; }
    public string CredentialType { get; set; } = "Certificate";
    public string Title { get; set; } = "";
    public DateTime IssuedAt { get; set; }
    public string? HolderName { get; set; }
    public string? InstitutionName { get; set; }
}

public class CredentialLookupResult
{
    public string PublicToken { get; set; } = "";
    public int Status { get; set; }
    public string? RevokedReason { get; set; }
    public string CredentialType { get; set; } = "Certificate";
    public string Title { get; set; } = "";
    public string InstitutionName { get; set; } = "";
    public DateTime IssuedAt { get; set; }
}

public record VerifyCredentialViewModel(string? Id, PublicCredential? Credential, string? Message, VerificationStatus? Status = null, string? Reason = null);
public sealed record PublicCredential(string PublicToken, string? DisplayId, string Title, string InstitutionName, string HolderName,
    string CredentialType, DateTime IssueDate, DateTime? RevokedAt, string Fingerprint, long? Sequence, Guid? KeyId,string? RevokedReason);
public sealed record LogPage(List<AuditLog> Rows, int Page, string? ActionFilter, string? Actor, DateTime? From, DateTime? To,string? Outcome);
public sealed record BulkError(int Line, string Reason);
public sealed record BulkResult(int Issued, List<BulkError> Errors);
