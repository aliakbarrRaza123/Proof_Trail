using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ProofTrail.Models;
namespace ProofTrail.Services;

public static class CredentialCryptography
{
    public static string Normalize(string? value) => (value ?? "").Trim().Normalize(NormalizationForm.FormC);
    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    private const string DisplayAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    public static bool IsToken(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    public static string NewDisplayId()
    {
        var bytes = RandomNumberGenerator.GetBytes(10);
        var symbols = new StringBuilder(16);
        var accumulator = 0;
        var bits = 0;
        foreach (var value in bytes)
        {
            accumulator = (accumulator << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                symbols.Append(DisplayAlphabet[(accumulator >> bits) & 31]);
            }
        }
        var code = symbols.ToString();
        return $"PT-{code[..4]}-{code[4..8]}-{code[8..12]}-{code[12..16]}";
    }
    // Explicit JSON property order and NFC. V2 additionally binds the public alias and issuer display name.
    public static byte[] Payload(SignedCredential c)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject(); w.WriteNumber("version", c.PayloadVersion ?? 2);
            w.WriteString("credentialId", c.Id.ToString("D")); w.WriteNumber("institutionId", c.InstitutionId);
            w.WriteString("registrationNumber", Normalize(c.RegistrationSnapshot));
            w.WriteString("holderUserId", c.HolderUserId); w.WriteString("holderName", Normalize(c.HolderNameSnapshot));
            w.WriteString("credentialType", Normalize(c.CredentialType)); w.WriteString("title", Normalize(c.Title));
            w.WriteString("program", Normalize(c.Program)); w.WriteString("grade", Normalize(c.Grade));
            w.WriteString("issueDate", c.IssueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            if(c.PayloadVersion>=3) w.WriteNumber("issuedAtTicks",c.IssuedAt.Ticks);
            w.WriteString("keyId", c.SigningKeyId?.ToString("D"));
            w.WriteString("publicToken", c.PublicToken); w.WriteString("institutionName", Normalize(c.InstitutionNameSnapshot));
            w.WriteEndObject();
        }
        return stream.ToArray();
    }
    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    public static bool EqualHash(string? a, string? b)
    {
        if (a?.Length != 64 || b?.Length != 64) return false;
        try { return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(a), Convert.FromHexString(b)); }
        catch (FormatException) { return false; }
    }
    public static bool VerifySignature(SignedCredential c,string publicKey)
    {
        if(c.Signature==null) return false;
        try { using var rsa=RSA.Create(); rsa.ImportFromPem(publicKey);
            return rsa.VerifyData(Payload(c),c.Signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pss); }
        catch(CryptographicException) { return false; }
        catch(ArgumentException) { return false; }
    }
    public static string EventHash(SignedCredential c,string type,int version) =>
        version==2 && type=="Revoked" ? Hash(JsonSerializer.SerializeToUtf8Bytes(new{
            c.PayloadHash,RevokedTicks=c.RevokedAt?.Ticks,c.RevokedReason,c.RevokedByUserId
        })) : c.PayloadHash??"";
    public static string EntryHash(LedgerEntry e) => e.HashVersion==2 ?
        Hash(JsonSerializer.SerializeToUtf8Bytes(new{
            e.HashVersion,e.Sequence,e.CredentialId,e.EventType,e.PayloadHash,e.PreviousHash,e.ActorUserId,Created=e.CreatedAt.Ticks
        })) : Hash(Encoding.UTF8.GetBytes(string.Join("|",
        e.Sequence.ToString(CultureInfo.InvariantCulture), e.CredentialId.ToString("D"), e.EventType, e.PayloadHash,
        e.PreviousHash, DateTime.SpecifyKind(e.CreatedAt, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture))));
    public static bool CheckLink(LedgerEntry e, long previousSequence, string previousHash) =>
        e.HashVersion is 1 or 2 && e.Sequence == previousSequence + 1 && EqualHash(e.PreviousHash, previousHash) && EqualHash(e.EntryHash, EntryHash(e));
}
