using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using ProofTrail.Models;
using ProofTrail.Services;
using ProofTrail.ViewModels;
using Xunit;
namespace ProofTrail.Tests;
public class IntegrityTests
{
    private static SignedCredential Credential() => new(){Id=Guid.Parse("00000000-0000-0000-0000-000000000001"),InstitutionId=5,
        HolderUserId="holder",HolderNameSnapshot="Ali",RegistrationSnapshot="REG-01",InstitutionNameSnapshot="Example University",
        Title="Software Engineering",CredentialType="Degree",Program="BSSE",Grade="A",IssueDate=new(2026,1,2),
        SigningKeyId=Guid.Parse("00000000-0000-0000-0000-000000000002"),PayloadVersion=2,PublicToken=new string('a',64)};
    [Fact] public void CanonicalPayloadIgnoresCultureAndNormalizesUnicode()
    {
        var c=Credential(); c.Title="  Caf\u00e9  "; var bytes=CredentialCryptography.Payload(c);
        var before=CultureInfo.CurrentCulture;
        try { CultureInfo.CurrentCulture=new("ar-SA"); c.Title="Cafe\u0301"; Assert.Equal(bytes,CredentialCryptography.Payload(c)); }
        finally { CultureInfo.CurrentCulture=before; }
    }
    [Theory]
    [InlineData("Id")][InlineData("InstitutionId")][InlineData("HolderUserId")][InlineData("HolderNameSnapshot")]
    [InlineData("RegistrationSnapshot")][InlineData("InstitutionNameSnapshot")][InlineData("Title")][InlineData("CredentialType")]
    [InlineData("Program")][InlineData("Grade")][InlineData("IssueDate")][InlineData("SigningKeyId")][InlineData("PublicToken")][InlineData("PayloadVersion")]
    public void EverySignedFieldChangesTheHash(string field)
    {
        var c=Credential(); var before=CredentialCryptography.Hash(CredentialCryptography.Payload(c));
        var p=typeof(SignedCredential).GetProperty(field)!;
        var type=Nullable.GetUnderlyingType(p.PropertyType)??p.PropertyType;
        p.SetValue(c,type==typeof(Guid)?Guid.NewGuid():type==typeof(int)?99:type==typeof(DateTime)?new DateTime(2020,2,3):"changed");
        Assert.False(CredentialCryptography.EqualHash(before,CredentialCryptography.Hash(CredentialCryptography.Payload(c))));
    }
    [Fact] public void SignatureRoundTripRejectsAnotherKeyAndChangedPayload()
    {
        var c=Credential(); using var signer=RSA.Create(2048); using var other=RSA.Create(2048);
        c.Signature=signer.SignData(CredentialCryptography.Payload(c),HashAlgorithmName.SHA256,RSASignaturePadding.Pss);
        Assert.True(CredentialCryptography.VerifySignature(c,signer.ExportSubjectPublicKeyInfoPem()));
        Assert.False(CredentialCryptography.VerifySignature(c,other.ExportSubjectPublicKeyInfoPem()));
        c.Title="Forged"; Assert.False(CredentialCryptography.VerifySignature(c,signer.ExportSubjectPublicKeyInfoPem()));
    }
    [Fact] public void ChainRejectsGapsChangedLinksAndChangedEvents()
    {
        var e=new LedgerEntry{Sequence=1,CredentialId=Credential().Id,EventType="Issued",PayloadHash=new string('a',64),PreviousHash=new string('0',64),CreatedAt=new(2026,1,2,3,4,5,DateTimeKind.Utc)};
        e.EntryHash=CredentialCryptography.EntryHash(e);
        Assert.True(CredentialCryptography.CheckLink(e,0,new string('0',64)));
        Assert.False(CredentialCryptography.CheckLink(e,1,new string('0',64)));
        Assert.False(CredentialCryptography.CheckLink(e,0,new string('b',64)));
        e.EventType="Revoked"; Assert.False(CredentialCryptography.CheckLink(e,0,new string('0',64)));
    }
    [Theory]
    [InlineData(false,false,true,VerificationStatus.NotFound)]
    [InlineData(true,false,true,VerificationStatus.Tampered)]
    [InlineData(true,true,true,VerificationStatus.Revoked)]
    [InlineData(true,true,false,VerificationStatus.Valid)]
    public void StatusPrecedence(bool exists,bool intact,bool revoked,VerificationStatus status) => Assert.Equal(status,VerificationResult.Decide(exists,intact,revoked));
    [Fact] public void TokensAreIndependentRandomAliases()
    {
        var a=CredentialCryptography.NewToken(); var b=CredentialCryptography.NewToken();
        Assert.True(CredentialCryptography.IsToken(a)); Assert.NotEqual(a,b);
        Assert.False(CredentialCryptography.IsToken(Guid.NewGuid().ToString()));
    }
    [Fact] public void CsvRequiresExactHeadersAndRejectsFormulaCells()
    {
        using var bad=new MemoryStream(Encoding.UTF8.GetBytes("Email,Title\na@b.com,Title"));
        Assert.NotEmpty(CredentialCsv.Parse(bad).Errors);
        using var formula=new MemoryStream(Encoding.UTF8.GetBytes(string.Join(',',CredentialCsv.Headers)+"\na@b.com,=SUM(A1),Degree,BSSE,A,2026-01-02"));
        Assert.Contains(CredentialCsv.Parse(formula).Errors,e=>e.Reason.Contains("Formula"));
    }
    [Fact] public void CsvValidatesDuplicateRowsAndDates()
    {
        var input=new IssueCredentialInput{HolderEmail="a@b.com",Title="Degree",IssueDate=new(2026,1,2)};
        Assert.Contains(CredentialCsv.ValidateRows([input,input],new(2026,1,3)),e=>e.Reason=="Duplicate row.");
        Assert.Contains(CredentialCsv.ValidateRows([input],new(2025,1,1)),e=>e.Reason.Contains("date"));
    }
    [Theory][InlineData(" =SUM(A1)")][InlineData("+cmd")][InlineData("-cmd")][InlineData("@cmd")][InlineData("\t=1")]
    public void CsvDangerousPrefixes(string cell)=>Assert.True(CredentialCsv.Dangerous(cell));
    [Fact] public void CsvParsesQuotedCommasAndRejectsInvalidUtf8()
    {
        using var good=new MemoryStream(Encoding.UTF8.GetBytes(string.Join(',',CredentialCsv.Headers)+"\na@b.com,\"Course, advanced\",Course,,,2026-01-02"));
        var result=CredentialCsv.Parse(good); Assert.Empty(result.Errors); Assert.Equal("Course, advanced",result.Rows.Single().Title);
        using var bad=new MemoryStream([0xff,0xff,0xff]); Assert.NotEmpty(CredentialCsv.Parse(bad).Errors);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void VerifyAuditRows(bool tamper)
    {
        var first=new AuditLog{Id=1,Action="Registered",TimestampUtc=DateTime.UtcNow};
        first.Hash=AuditLogger.Compute(first);
        var second=new AuditLog{Id=2,PreviousHash=first.Hash,Action="CredentialIssued"};
        second.Hash=AuditLogger.Compute(second);
        if(tamper) second.ActorRole="Changed";
        long cursor=0;
        var previous=new string('0',64);
        var failure=AuditLogger.VerifyPage([first,second],ref cursor,ref previous);
        Assert.Equal(tamper?2L:(long?)null,failure);
    }

    [Fact]
    public void ExternalProviderPublishesOnlyPublicMaterial()
    {
        using var rsa=RSA.Create(2048);
        var settings=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["Signing:PrivateKeyPem"]=rsa.ExportPkcs8PrivateKeyPem()}).Build();
        using var provider=new SigningKeyProvider(settings,null!,null!);
        Assert.Equal(rsa.ExportSubjectPublicKeyInfoPem(),provider.PublicKeyPem);
        var c=Credential();
        c.PayloadVersion=3;
        c.SigningKeyId=provider.KeyId;
        c.IssuedAt=DateTime.UtcNow;
        c.Signature=provider.Sign(CredentialCryptography.Payload(c));
        Assert.True(CredentialCryptography.VerifySignature(c,provider.PublicKeyPem));
        c.IssuedAt=c.IssuedAt.AddTicks(1);
        Assert.False(CredentialCryptography.VerifySignature(c,provider.PublicKeyPem));
    }

    [Fact]
    public void CsvRejects501Records()
    {
        var csv=string.Join(',',CredentialCsv.Headers)+"\n"+string.Concat(Enumerable.Repeat("a@b.test,Course,Course,,,2020-01-01\n",501));
        using var stream=new MemoryStream(Encoding.UTF8.GetBytes(csv));
        Assert.Contains(CredentialCsv.Parse(stream).Errors,e=>e.Reason.Contains("500"));
    }
}
