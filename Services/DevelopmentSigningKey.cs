using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
namespace ProofTrail.Services;

// A stable signing key store separate from web-app cookie Data Protection.
public static class DevelopmentSigningKey
{
    public const string LegacyFile="development.rsa.protected";
    public const string CurrentFile="development.rsa.v2.protected";
    public const string LegacyPurpose="ProofTrail.Development.RSA.v1";
    private const string NewPurpose="ProofTrail.Development.RSA.v2";
    public static byte[] Load(string directory,IDataProtectionProvider legacyProvider,string? legacyApplicationName=null)
    {
        Directory.CreateDirectory(directory);
        var ring=Directory.CreateDirectory(Path.Combine(directory,"signing-key-ring"));
        var provider=DataProtectionProvider.Create(ring,b=>{
            b.SetApplicationName("ProofTrail.Signing.v2");
            if(OperatingSystem.IsWindows()) b.ProtectKeysWithDpapi();
        });
        var protector=provider.CreateProtector(NewPurpose);
        var path=Path.Combine(directory,CurrentFile);
        if(!File.Exists(path))
        {
            var legacy=Path.Combine(directory,LegacyFile);
            byte[] raw;
            if(File.Exists(legacy))
            {
                var encrypted=File.ReadAllBytes(legacy);
                try { raw=legacyProvider.CreateProtector(LegacyPurpose).Unprotect(encrypted); }
                catch(CryptographicException)
                {
                    // Use the original app identity and the original Windows user's key ring.
                    if(string.IsNullOrWhiteSpace(legacyApplicationName))
                        throw new InvalidOperationException("Old signing key could not be decrypted. Run --prepare-local-signing-key in the original working project or configure Signing:LegacyApplicationName. Do not delete the key.");
                    var root=OperatingSystem.IsWindows()
                        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ASP.NET","DataProtection-Keys")
                        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".aspnet","DataProtection-Keys");
                    if(!Directory.Exists(root)) throw new InvalidOperationException("Original Data Protection key ring not found.");
                    var original=DataProtectionProvider.Create(new DirectoryInfo(root),b=>b.SetApplicationName(legacyApplicationName));
                    try { raw=original.CreateProtector(LegacyPurpose).Unprotect(encrypted); }
                    catch(CryptographicException) { throw new InvalidOperationException("Could not recover the old signing key with the supplied application identity. Restore the original key ring and application identity."); }
                }
            }
            else
            {
                using var generated=RSA.Create(3072);
                raw=generated.ExportPkcs8PrivateKey();
            }
            var temporary=path+"."+Guid.NewGuid().ToString("N");
            try
            {
                // Verify the imported legacy material before saving. Keep the original file unchanged.
                using var rsa=RSA.Create();
                rsa.ImportPkcs8PrivateKey(raw,out var read);
                if(read!=raw.Length || rsa.KeySize is <2048 or >4096) throw new CryptographicException("Invalid legacy RSA key.");
                SigningKeySetup.WriteNewFile(temporary,protector.Protect(raw));
                try { File.Move(temporary,path); }
                catch(IOException) when(File.Exists(path)) { }
            }
            finally { CryptographicOperations.ZeroMemory(raw); File.Delete(temporary); }
        }
        return protector.Unprotect(File.ReadAllBytes(path));
    }
}
