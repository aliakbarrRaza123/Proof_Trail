using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
namespace ProofTrail.Services;

public interface ISigningKeyProvider
{
    Guid KeyId {get;}
    string PublicKeyPem {get;}
    byte[] Sign(byte[] payload);
}

public sealed class SigningKeyProvider : ISigningKeyProvider, IDisposable
{
    private readonly RSA rsa=RSA.Create();
    public string PublicKeyPem {get;}
    public Guid KeyId {get;}
    public SigningKeyProvider(IConfiguration config,IHostEnvironment environment,IDataProtectionProvider protection)
    {
        var pem=config["Signing:PrivateKeyPem"];
        var base64=config["Signing:PrivateKeyPkcs8Base64"];
        if(!string.IsNullOrWhiteSpace(pem) && !string.IsNullOrWhiteSpace(base64))
            throw new InvalidOperationException("Configure only one signing private key.");
        if(!string.IsNullOrWhiteSpace(pem))
        {
            if(!pem.Contains("PRIVATE KEY-----",StringComparison.Ordinal))
                throw new InvalidOperationException("Configure a private RSA PEM.");
            rsa.ImportFromPem(pem);
        }
        else if(!string.IsNullOrWhiteSpace(base64))
        {
            byte[] raw;
            try { raw=Convert.FromBase64String(base64); }
            catch(FormatException) { throw new InvalidOperationException("Signing:PrivateKeyPkcs8Base64 is not valid Base64."); }
            try { rsa.ImportPkcs8PrivateKey(raw,out var read); if(read!=raw.Length) throw new CryptographicException("Invalid private key length."); }
            finally { CryptographicOperations.ZeroMemory(raw); }
        }
        else if(environment.IsDevelopment())
        {
            var directory=SigningKeySetup.ProfileDirectory(environment);
            var key=DevelopmentSigningKey.Load(directory,protection,config["Signing:LegacyApplicationName"]);
            try { rsa.ImportPkcs8PrivateKey(key,out _); }
            finally { CryptographicOperations.ZeroMemory(key); }
        }
        else throw new InvalidOperationException("Configure Signing:PrivateKeyPem or Signing:PrivateKeyPkcs8Base64 outside Development.");
        if(rsa.KeySize is <2048 or >4096) throw new InvalidOperationException("RSA must be 2048 to 4096 bits.");
        PublicKeyPem=rsa.ExportSubjectPublicKeyInfoPem();
        KeyId=new Guid(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()).AsSpan(0,16));
    }
    public byte[] Sign(byte[] payload)
    {
        lock(rsa) return rsa.SignData(payload,HashAlgorithmName.SHA256,RSASignaturePadding.Pss);
    }
    // Only used by the explicit offline development provisioning command.
    internal byte[] ExportPrivateKey() => rsa.ExportPkcs8PrivateKey();
    public void Dispose()=>rsa.Dispose();
}
