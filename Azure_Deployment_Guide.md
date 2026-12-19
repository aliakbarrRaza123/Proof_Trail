# ProofTrail | Azure deployment and signing fix

This guide updates the Dapper-based version. It does not use EF or change your existing Azure resources. Local and Azure databases remain separate.

## 1. Apply the patch

Stop the running applications in Visual Studio. Back up the current code and databases. Extract the patch ZIP and copy its contents into the existing solution folder containing Program.cs and ProofTrail.csproj. Do not paste another whole project into it. The patch replaces Program.cs, SigningKeyProvider.cs, CredentialSecurity.cs, DatabaseSetup.cs and adds two signing helper files and tests. It does not overwrite appsettings.json or local connection strings.

Remove any temporary SetApplicationName call that hardcodes a project directory. The replacement Program.cs already omits it. Keep any unrelated local customizations by merging them.

Run in the project directory:

```powershell
dotnet build ProofTrail.sln
dotnet test ProofTrail.sln
```

## 2. Fix the local cloned project permanently

The old app stored one encrypted development RSA key at %LOCALAPPDATA%\ProofTrail\development.rsa.protected. Web Data Protection isolated apps by content root, so Clone could not decrypt a key created by Professional.

The new code uses a signing-specific, stable application identity and a dedicated key ring. It creates %LOCALAPPDATA%\ProofTrail\development.rsa.v2.protected and signing-key-ring. On Windows the new key ring is protected by the current user's DPAPI. These files belong outside source control. Normal login cookies still use the application's regular Data Protection system.

If Professional is the version that last successfully decrypted the old key, apply the patch there and run once:

```powershell
dotnet run --launch-profile ProofTrail -- --prepare-local-signing-key
```

This only prepares the key; it does not connect to a database. The command prints a public key ID, not the secret. The original key file is retained. It migrates the same RSA private key and keeps the same public key ID.

If preparing from Clone only, tell the app the original application identity. For the user's previously observed path (adjust it if the original identity differs):

```powershell
$env:Signing__LegacyApplicationName = 'D:\Documents\5th Semester\Web Technologies\Semester Project\ProofTrail_Professional\'
dotnet run --launch-profile ProofTrail -- --prepare-local-signing-key
Remove-Item Env:Signing__LegacyApplicationName
```

This fallback reads the original Windows LocalAppData ASP.NET Data Protection key ring and requires the same Windows user. If the exact identity or original key ring is unavailable, the command stops. Do not delete the old key. Try the original working project or recover the original key ring. If needed, obtain the exact old application discriminator from the original working app after builder.Build() using:

```csharp
Console.WriteLine(app.Services.GetRequiredService<
    Microsoft.Extensions.Options.IOptions<
    Microsoft.AspNetCore.DataProtection.DataProtectionOptions>>()
    .Value.ApplicationDiscriminator);
```

After a successful migration, both patched versions can load the new stable key without a legacy application name. Backup both the original and stable protected files and the key rings securely. Windows DPAPI protection requires the original Windows user and machine. A local user profile alone is not a portable Azure key.

## 3. Decide which key Azure needs

In the **Azure** ProofTrail database (not LocalDB), run this diagnostic query in SQL Server Object Explorer or Azure SQL Query Editor:

```sql
IF COL_LENGTH('dbo.IssuedCredentials','PayloadVersion') IS NOT NULL
    EXEC(N'SELECT SigningKeyId, COUNT(*) AS Credentials
           FROM dbo.IssuedCredentials
           WHERE PayloadVersion=3 GROUP BY SigningKeyId');
```

If there are already version 3 records, preserve the existing private key that matches their SigningKeyId. If Azure already has Signing__PrivateKeyPem, leave it unchanged. The latest code supports it as well as the Base64 setting. Do not configure both. If those records were signed locally and migrated to Azure, use the same local key. If the key cannot be recovered, stop and investigate rather than re-signing records. The startup check prevents a wrong key from quietly invalidating existing credentials.

If Azure has no version 3 records, prepare a **new production key** locally (the two environments should normally have independent signing keys):

```powershell
dotnet run --launch-profile ProofTrail -- --prepare-azure-key
```

Only if deliberately using existing local signed records on Azure, use this instead:

```powershell
dotnet run --launch-profile ProofTrail -- --prepare-azure-key-from-local
```

These commands write a single-line Base64 PKCS#8 private key into %LOCALAPPDATA%\ProofTrail\azure-signing-key.key, outside the project. They refuse to replace an existing file and never print its contents. Base64 is encoding, not encryption. Keep the staging file private under the Windows user profile and move it to secure secret storage after setup. Keep a secure backup of the production key; do not regenerate it after deployment.

## 4. Azure portal configuration

Open the EXISTING Azure App Service used by your project. No new hosting service or paid tool is required for updating it.

In Settings → Environment variables → App settings, configure:

| Name | Value |
| --- | --- |
| ASPNETCORE_ENVIRONMENT | Production |
| Public__BaseUrl | The exact HTTPS origin of this App Service |
| Signing__PrivateKeyPkcs8Base64 | Contents of the production key file (unless using an existing Signing__PrivateKeyPem) |
| Database__AutoMigrate | true temporarily for the first schema update |
| Admin__Email | Only necessary if the target database has no Admin |
| Admin__Password | Only necessary if the target database has no Admin |

For the Base64 key, copy directly on your Windows PC without printing it:

```powershell
Get-Content -Raw "$env:LOCALAPPDATA\ProofTrail\azure-signing-key.key" | Set-Clipboard
```

Paste only into the secret value in Azure portal, save, then clear the clipboard:

```powershell
Set-Clipboard -Value ""
```

Do not post the key to chat or put it in appsettings.json, a screenshot, Git or a publish profile. If your Azure configuration already uses Signing__PrivateKeyPem, keep that value and omit Signing__PrivateKeyPkcs8Base64.

Keep the working Azure SQL connection string. In the **same** Environment variables screen, either use App settings name ConnectionStrings__DefaultConnection OR the existing Connection strings tab with name DefaultConnection and type SQLAzure. Avoid conflicting settings. The value should target the Azure SQL server and existing Azure database, with Encrypt=True and TrustServerCertificate=False; use the existing secure login or identity configuration. Do not use a LocalDB connection string in Azure. Ensure the approved App Service connectivity to SQL Server and the database login permissions are configured.

The updated DatabaseSetup opens the target Azure database directly, so it does not require access to master or CREATE DATABASE permission. Database must already exist in Azure. The temporary Database__AutoMigrate setting requires schema modification privileges. It archives the old audit table and drops obsolete encrypted private-key storage. Make sure there is a backup/restore point and upgrade a copy if your data is important. When deployed and validated, set Database__AutoMigrate=false and use a least-privilege database identity. If an Admin already exists, no new Admin secret is needed.

Portal runtime stack should match net10.0. Keep HTTPS Only enabled. For an existing profile targeting Windows use .NET 10 framework-dependent if available on the selected app. If unavailable, choose a compatible self-contained Windows or Linux architecture for the actual platform and plan; note the larger upload. Do not switch hosting platforms casually.

## 5. Publish latest code from Visual Studio

1. Open the updated project, build Release and test it locally.
2. In Solution Explorer right-click ProofTrail (the web project) → Publish.
3. If your existing Azure publish profile points to the intended app, select it. Otherwise New profile → Azure → Azure App Service (Windows or Linux matching the existing app) → choose your subscription and **existing** ProofTrail App Service → Finish.
4. Open profile settings and confirm Release, net10.0, and the correct deployment mode.
5. Click Publish. This updates the existing website files.
6. Inspect publish output and Azure App Service Log stream. The first startup should perform the Dapper schema update and seed missing roles/permissions.
7. Open the HTTPS website, test login and verification. Once schema update succeeded, set Database__AutoMigrate=false in Azure. Remove bootstrap Admin password from App Service settings after the initial account is created.

Optional pre-publish local build of deployable files (for inspection, no upload):

```powershell
dotnet publish ProofTrail.csproj -c Release -o "$env:TEMP\ProofTrailPublish"
```

The publish output does not contain the external signing key. User-secrets do not automatically transfer to Azure.

## 6. Test the deployment

- Login as Admin, Issuer and Holder.
- Approve an institution or use an approved one; issue one test credential.
- Verify from its QR link, download the PDF, verify the ledger and Audit chain.
- Check /.well-known/prooftrail-public-key in the deployed origin. It should contain only a public PEM. Record the public key or ID, restart App Service, and confirm the same public key and existing certificate still verify.
- If startup fails, inspect Log stream. A key mismatch calls for restoring the correct private key, not deleting credentials.
- If you imported older unsigned records, use the existing approved institution to review and reissue them. This update does not silently sign legacy records.

Microsoft documentation:
- https://learn.microsoft.com/aspnet/core/security/data-protection/configuration/overview
- https://learn.microsoft.com/azure/app-service/web-sites-configure
- https://learn.microsoft.com/aspnet/core/host-and-deploy/azure-apps/
- https://learn.microsoft.com/visualstudio/deployment/quickstart-deploy-to-azure

## Validation of this patch

- .NET 10 build: 0 errors, 0 warnings.
- xUnit: 49 passed, 0 failed, 0 skipped, including the SQL Server Express integration test and key mismatch check.
- The local signing preparation command returned the same key ID from two different content-root directories. Azure preparation preserved its existing key on rerun.
- Release folder publish succeeded. No Azure deployment was performed; Windows DPAPI and the actual Azure resources still need validation on the target environment.
