using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
namespace ProofTrail.Services;

public static class SigningKeySetup
{
    internal static string ProfileDirectory(IHostEnvironment environment)
    {
        var directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ProofTrail");
        var relative=Path.GetRelativePath(environment.ContentRootPath,directory);
        if(!Path.IsPathFullyQualified(directory) || !Path.IsPathRooted(relative) &&
            relative!=".." && !relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal))
            throw new InvalidOperationException("Use a profile outside the source tree for signing keys.");
        Directory.CreateDirectory(directory);
        return directory;
    }
    internal static void WriteNewFile(string path,byte[] content)
    {
        var options=new FileStreamOptions{Mode=FileMode.CreateNew,Access=FileAccess.Write,Share=FileShare.None};
        if(!OperatingSystem.IsWindows()) options.UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite;
        using var stream=new FileStream(path,options);
        stream.Write(content);
    }

    // Run locally, before opening a database. Never log the private key.
    public static bool Handle(string[] args,WebApplication app)
    {
        if(!args.Any(a=>a is "--prepare-local-signing-key" or "--prepare-azure-key" or "--prepare-azure-key-from-local"))
            return false;
        if(!app.Environment.IsDevelopment())
            throw new InvalidOperationException("Key provisioning commands are for your local Development environment only.");
        if(args.Contains("--prepare-local-signing-key"))
        {
            var local=app.Services.GetRequiredService<ISigningKeyProvider>();
            Console.WriteLine($"Local signing key ready. Key ID: {local.KeyId}");
            return true;
        }
        var directory=ProfileDirectory(app.Environment);
        var path=Path.Combine(directory,"azure-signing-key.key");
        if(File.Exists(path))
        {
            Console.WriteLine($"Existing Azure key file preserved: {path}");
            return true;
        }
        byte[] raw;
        if(args.Contains("--prepare-azure-key-from-local"))
        {
            // The normal provider loads and migrates the original key without changing its identity.
            using var local=new SigningKeyProvider(app.Configuration,app.Environment,
                app.Services.GetRequiredService<IDataProtectionProvider>());
            raw=local.ExportPrivateKey();
        }
        else
        {
            using var rsa=RSA.Create(3072);
            raw=rsa.ExportPkcs8PrivateKey();
        }
        byte[]? encoded=null;
        try
        {
            encoded=Encoding.ASCII.GetBytes(Convert.ToBase64String(raw));
            WriteNewFile(path,encoded);
            using var rsa=RSA.Create();
            rsa.ImportPkcs8PrivateKey(raw,out _);
            Console.WriteLine($"Azure key ID: {new Guid(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()).AsSpan(0,16))}");
            Console.WriteLine($"Private key stored outside repository: {path}");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
            if(encoded!=null) CryptographicOperations.ZeroMemory(encoded);
        }
        return true;
    }
}
