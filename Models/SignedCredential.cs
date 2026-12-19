namespace ProofTrail.Models;

// Internal identifiers never belong in browser/PDF view models.
public sealed class SignedCredential
{
    public Guid Id { get; set; }
    public string PublicToken { get; set; } = "";
    public string? DisplayId { get; set; }
    public int InstitutionId { get; set; }
    public string HolderUserId { get; set; } = "";
    public string IssuerUserId { get; set; } = "";
    public string HolderNameSnapshot { get; set; } = "";
    public string RegistrationSnapshot { get; set; } = "";
    public string InstitutionNameSnapshot { get; set; } = "";
    public string CredentialType { get; set; } = "Certificate";
    public string Title { get; set; } = "";
    public string? Program { get; set; }
    public string? Grade { get; set; }
    public DateTime IssueDate { get; set; }
    public DateTime IssuedAt { get; set; }
    public int Status { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokedReason { get; set; }
    public string? RevokedByUserId { get; set; }
    public string? PayloadHash { get; set; }
    public byte[]? Signature { get; set; }
    public Guid? SigningKeyId { get; set; }
    public int? PayloadVersion { get; set; }
}
public sealed class InstitutionKey
{
    public Guid KeyId { get; set; }
    public int InstitutionId { get; set; }
    public string PublicKeyPem { get; set; } = "";
}
public sealed class LedgerEntry
{
    public int HashVersion {get;set;}=1;
    public long Sequence { get; set; }
    public Guid CredentialId { get; set; }
    public string EventType { get; set; } = "";
    public string PayloadHash { get; set; } = "";
    public string PreviousHash { get; set; } = "";
    public string EntryHash { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string ActorUserId { get; set; } = "";
}
public sealed class LedgerAudit
{
    public long Id { get; set; }
    public DateTime RunAt { get; set; }
    public long EntriesChecked { get; set; }
    public string Status { get; set; } = "Intact";
    public long? FirstBrokenSequence { get; set; }
    public string? FailureReason { get; set; }
    public long DurationMs { get; set; }
}
public enum VerificationStatus { NotFound, Tampered, Revoked, Valid }
public sealed record VerificationResult(VerificationStatus Status, string? Reason, SignedCredential? Credential, long? Sequence)
{
    public static VerificationStatus Decide(bool exists, bool intact, bool revoked) =>
        !exists ? VerificationStatus.NotFound : !intact ? VerificationStatus.Tampered : revoked ? VerificationStatus.Revoked : VerificationStatus.Valid;
}
