# ProofTrail

An ASP.NET Core MVC credential workspace using .NET 10, SQL Server, Dapper, custom Identity stores, SignalR and Bootstrap. This update adds a separate public reference, signed credentials, a tamper-evident ledger and a redesigned interface. Local development is the default; this package does not deploy anything.

## Live Website

[View the previously deployed ProofTrail application](https://prooftrail-aliakbar021-crenacfzcqh0g4fu.uaenorth-01.azurewebsites.net/)

The existing Azure deployment is separate from this source package. These changes appear online only after a deliberate publish and configuration update. Its availability/current version was not checked during this change.

## Security setup on Windows

Use the .NET 10 SDK and SQL Server Express 2022. Open PowerShell in the directory containing ProofTrail.sln. The checked-in connection uses LocalDB. For a new named Express database using Windows authentication, run

```powershell
dotnet restore ProofTrail.sln
dotnet build ProofTrail.sln
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=.\SQLEXPRESS;Database=ProofTrailDapper;Trusted_Connection=True;TrustServerCertificate=True" --project ProofTrail.csproj
.\scripts\Setup-Local.ps1
dotnet run --project ProofTrail.csproj --launch-profile ProofTrail -- --migrate-only
dotnet run --project ProofTrail.csproj --launch-profile ProofTrail
```

Open http://localhost:5080. The setup script prompts for Admin:Email and Admin:Password and pipes JSON to user-secrets. Development also runs the SQL setup automatically at startup, so the --migrate-only line is optional. The first startup creates one Admin if none exists. A matching non-Admin account causes startup to fail so it cannot silently gain privileges. Once seeded, remove Admin:Password from user-secrets. Re-running the seeder preserves existing accounts and checkbox changes. There is no public Admin registration route.

Register a Holder and an Issuer in separate browser profiles. Approve the institution from Admin. Issue a certificate to the Holder email, download the PDF, scan its QR code and verify again after revocation. The public reason should contain no private information.

## Dapper database setup and upgrades

**Back up an existing ProofTrail database and its old key material before upgrading.** Try the upgrade on a copy first. The Windows example above uses a new database name. Use only an empty database or the supplied ProofTrail schema. Restore a backup to roll back.

1. Program.cs calls DatabaseSetup.InitializeAsync in Development or when you pass --migrate-only. This switch belongs to ProofTrail. No extra database tooling is needed.
2. Data/DatabaseSetup.cs reads DefaultConnection and uses Dapper to check whether the database exists. It creates the database if missing. A SQL application lock serializes setup. A transaction protects the schema changes.
3. Data/Schema.sql contains the CREATE TABLE and ALTER TABLE statements. IF OBJECT_ID and COL_LENGTH checks let the same script run again without recreating tables or clearing saved choices. The script adds AspNetRoleClaims, PermissionSeeds and the audit and ledger constraints.
4. Setup archives old unchained audit records under LegacyAuditLogs. Restrict that archive to authorized operators. The new viewer covers the chained table only. Duplicate ledger predecessors stop the upgrade for investigation.
5. The script drops the legacy EncryptedPrivateKey column, deactivates the old keys and retains their public PEMs for version 2 verification. New version 3 credentials use one platform key. Historical ledger hashes retain their original coverage. Unsigned rows are never silently signed at startup. Review and reissue those through an approved institution.
6. During normal startup, Data/PermissionSeeder.cs creates missing roles and the first Admin through Identity. Identity calls the custom Dapper stores to write the actual SQL rows.

Use the built-in --migrate-only command under a deployment identity with schema rights. Production has automatic migration off by default. Use separate runtime credentials via ConnectionStrings__DefaultConnection, valid TLS certificates, Public__BaseUrl set to the externally visible HTTPS origin, and Admin__Email and Admin__Password for initial provisioning. A production deployment should restrict AllowedHosts and list only trusted reverse proxies under Proxy:KnownProxies. Do not use the local TrustServerCertificate shortcut in production.

## Azure deployment

See [Azure_Deployment_Guide.md](Azure_Deployment_Guide.md) for the local key migration, production provisioning command, Azure SQL upgrade, and Visual Studio publish steps. The new local signing store is independent of the project directory. Existing version 3 credentials must retain their matching key.

## Keys and verification

Provide Signing:PrivateKeyPem or Signing:PrivateKeyPkcs8Base64 through development user-secrets or the corresponding Signing__ environment variable. Configure only one. Production requires an explicit stable key. Development migrates the legacy protected key unchanged to a dedicated, encrypted signing store under LocalApplicationData/ProofTrail/development.rsa.v2.protected, with the signing-key-ring directory and a stable application identity. Preserve both the key file and its key ring. If the legacy key cannot be recovered, the provider will not overwrite it. See the deployment guide. User-secrets are local development storage. The startup check prevents using a different platform key with existing version 3 credentials.

GET /.well-known/prooftrail-public-key exports the current public PEM. Public /verify/{id} accepts a random 64-character lowercase hex reference. Older /Verify/Index/{id} links still work. Verification checks SHA-256, RSA-PSS, issue and revocation events and their immediate predecessors. Admin → Ledger integrity runs a full walk. New revocation events bind the date, reason and actor. The original issuance remains in the ledger.

## Permissions

| Workspace | Default database role claims |
| --- | --- |
| Admin | institutions.approve, users.manage, credentials.view_all, credentials.download, ledger.audit, auditlog.view |
| Issuer | institutions.manage_own, credentials.view_own, credentials.issue, credentials.bulk_issue, credentials.revoke, credentials.download |
| Holder | credentials.view_own, credentials.download |
| Verifier | Anonymous verification and QR lookup |

Admin → Role permissions toggles supported actions within each role. The editor itself requires Admin so an administrator can recover from clearing every permission. RoleManager changes the role concurrency stamp on each save. The handler rechecks membership and stamp on each request and caches claims for 30 seconds per stamp. Use RoleManager for edits. Direct SQL changes bypass the edit audit and stamp invalidation. Queries restrict dashboard rows by signed-in user. Issuance and revocation recheck ownership and approval inside the ledger transaction. Users → Unlock clears Identity lockout and records the action.

## Middleware and security notes

Forwarded headers → request timing → production exception handler, HSTS and HTTPS redirect → security headers → static files → routing → rate limiter → session → authentication → authorization and denial audit → MVC, Razor Pages, SignalR and public key endpoints.

- Bootstrap and JavaScript are served locally. Structured console logs use endpoint names, HTTP method, status, elapsed time and authenticated user ID. Keep verbose framework request logging off. Configure proxy logs to omit raw references and query strings.
- Per-IP fixed windows permit 30 verification requests and 5 login POSTs per minute per process. A rejection returns 429. Public verification samples about 10% of attempts. Protect audit data containing emails and IP addresses.
- Bulk import accepts UTF-8 CSV up to 2 MiB and 500 rows. Use the downloaded header order. Date format is yyyy-MM-dd. Validation collects row errors before an all-or-nothing issue transaction. A malformed CSV structure can stop parsing.
- Audit logs use SHA-256 over the previous hash and a fixed-order JSON record with UTC ticks. Both chains serialize writers through transaction-owned SQL application locks and enforce unique previous hashes. Grant the runtime principal SELECT and INSERT only on dbo.AuditLogs and dbo.LedgerEntries. Avoid db_owner, schema modification privileges and broad writer roles. For example, after creating a runtime user, apply

```sql
GRANT SELECT, INSERT ON dbo.AuditLogs TO [ProofTrailRuntime];
DENY UPDATE, DELETE ON dbo.AuditLogs TO [ProofTrailRuntime];
GRANT SELECT, INSERT ON dbo.LedgerEntries TO [ProofTrailRuntime];
DENY UPDATE, DELETE ON dbo.LedgerEntries TO [ProofTrailRuntime];
```

The remaining business tables require their normal scoped read/write permissions. A chain cannot independently detect removal of a complete suffix or a privileged rewrite of every affected hash. Preserve trusted external checkpoints and backups. Admin → Security activity → Verify audit chain reports the first mismatch through the current high-water mark.

## Tests

```powershell
dotnet test ProofTrail.sln
$env:PROOFTRAIL_TEST_SQL = 'Server=.\SQLEXPRESS;Database=master;Trusted_Connection=True;TrustServerCertificate=True'
dotnet test ProofTrail.sln
Remove-Item Env:PROOFTRAIL_TEST_SQL
```

The SQL integration test requires permission to create and drop a disposable database. It overrides the catalog with a random ProofTrailTest_ name. It repeats the Dapper setup on a new database and a simulated legacy schema, then exercises seed persistence, cache invalidation, rollback, concurrent writes, revocation and tampering. Without the environment variable the integration test is skipped. Deliberate corruption occurs only in this isolated test database.
