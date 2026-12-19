using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using ProofTrail.Services;
using Xunit;
namespace ProofTrail.Tests;
public class SigningSetupTests
{
    [Fact]
    public void MovingProjectPreservesExistingRsaKey()
    {
        var dir=Path.Combine(Path.GetTempPath(),"ProofTrailSigningTest-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var original=new EphemeralDataProtectionProvider();
            using var signer=RSA.Create(2048);
            var raw=signer.ExportPkcs8PrivateKey();
            var old=original.CreateProtector(DevelopmentSigningKey.LegacyPurpose).Protect(raw);
            var path=Path.Combine(dir,DevelopmentSigningKey.LegacyFile);
            File.WriteAllBytes(path,old);
            Assert.Throws<InvalidOperationException>(()=>DevelopmentSigningKey.Load(dir,new EphemeralDataProtectionProvider()));
            Assert.False(File.Exists(Path.Combine(dir,DevelopmentSigningKey.CurrentFile)));
            Assert.Equal(old,File.ReadAllBytes(path));
            var migrated=DevelopmentSigningKey.Load(dir,original);
            Assert.Equal(raw,migrated);
            Assert.Equal(raw,DevelopmentSigningKey.Load(dir,new EphemeralDataProtectionProvider()));
            Assert.Equal(old,File.ReadAllBytes(path));
        }
        finally { Directory.Delete(dir,true); }
    }
    [Fact]
    public void NewLocalKeyIsStableAcrossApplications()
    {
        var dir=Path.Combine(Path.GetTempPath(),"ProofTrailSigningTest-"+Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Equal(DevelopmentSigningKey.Load(dir,new EphemeralDataProtectionProvider()),
                DevelopmentSigningKey.Load(dir,new EphemeralDataProtectionProvider()));
        }
        finally { Directory.Delete(dir,true); }
    }
    [Fact]
    public void AzureSingleLineKeyPreservesIdentityOfPem()
    {
        using var rsa=RSA.Create(2048);
        var raw=rsa.ExportPkcs8PrivateKey();
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["Signing:PrivateKeyPkcs8Base64"]=Convert.ToBase64String(raw)
        }).Build();
        using var provider=new SigningKeyProvider(config,null!,null!);
        Assert.Equal(rsa.ExportSubjectPublicKeyInfoPem(),provider.PublicKeyPem);
        Assert.Equal(new Guid(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()).AsSpan(0,16)),provider.KeyId);
    }
}
