using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using ProofTrail.IdentityStores;
using ProofTrail.Models;
using ProofTrail.Repositories;
using ProofTrail.Security;
using ProofTrail.Services;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using ProofTrail.Data;
using Xunit;
namespace ProofTrail.Tests;

public sealed class ExpressFactAttribute : FactAttribute
{
    public ExpressFactAttribute()
    {
        if(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PROOFTRAIL_TEST_SQL")))
            Skip="Set PROOFTRAIL_TEST_SQL to enable disposable SQL Server integration tests.";
    }
}
public class SqlServerTests
{
    private sealed class Notifications : INotificationService
    {
        public Task QueueAsync(string userId,string title,string message,string targetPath)=>Task.CompletedTask;
        public Task PublishAsync(IEnumerable<string> userIds)=>Task.CompletedTask;
        public Task<List<string>> QueueForAdminsAsync(string name)=>Task.FromResult(new List<string>());
    }

    [ExpressFact]
    public async Task FreshDatabase()
    {
        var settings=new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("PROOFTRAIL_TEST_SQL"));
        string name="ProofTrailTest_"+Guid.NewGuid().ToString("N");
        settings.InitialCatalog=name;
        settings.Pooling=false;
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["ConnectionStrings:DefaultConnection"]=settings.ConnectionString,
            ["Admin:Email"]="bootstrap@example.test",
            ["Admin:Password"]=Guid.NewGuid().ToString("N")+"!Aa1"
        }).Build();
        settings.InitialCatalog="master";
        await using var master=new SqlConnection(settings.ConnectionString);
        await master.OpenAsync();
        try
        {
            using var db=new SqlDatabase(config);
            await DatabaseSetup.InitializeAsync(db);
            await DatabaseSetup.InitializeAsync(db,createIfMissing:false);
            var con=await db.OpenAsync();
            Assert.Equal(1,await con.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sys.tables WHERE name='AspNetRoleClaims'"));
            // Simulate an upgrade from the original unchained audit schema on a disposable database.
            await con.ExecuteAsync("""
                EXEC sys.sp_rename N'dbo.AuditLogs',N'TestEmptyAudit';
                """ );
            await con.ExecuteAsync("""
                CREATE TABLE dbo.AuditLogs(Id bigint PRIMARY KEY,OccurredAt datetime2 NOT NULL);
                INSERT dbo.AuditLogs VALUES(1,SYSUTCDATETIME());
                ALTER TABLE dbo.InstitutionKeys ADD EncryptedPrivateKey varbinary(max) NULL;
                """);
            await DatabaseSetup.InitializeAsync(db);
            await DatabaseSetup.InitializeAsync(db);
            Assert.Equal(1,await con.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.LegacyAuditLogs"));
            Assert.Null(await con.ExecuteScalarAsync<int?>("SELECT COL_LENGTH('dbo.InstitutionKeys','EncryptedPrivateKey')"));
            var services=new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IConfiguration>(config);
            services.AddHttpContextAccessor();
            services.AddMemoryCache();
            services.AddScoped<SqlDatabase>();
            services.AddSingleton(EntityMaps.Institutions);
            services.AddScoped<IInstitutionRepository,InstitutionRepository>();
            services.AddScoped<IGrants,Grants>();
            services.AddScoped<IAuditLogger,AuditLogger>();
            services.AddScoped<PermissionSeeder>();
            services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole>()
                .AddUserStore<DapperUserStore>().AddRoleStore<DapperRoleStore>();
            using var rsa=RSA.Create(2048);
            config["Signing:PrivateKeyPem"]=rsa.ExportPkcs8PrivateKeyPem();
            services.AddSingleton<ISigningKeyProvider>(_=>new SigningKeyProvider(config,null!,null!));
            services.AddSingleton<INotificationService,Notifications>();
            services.AddAuthorizationCore();
            services.AddSingleton<IAuthorizationHandler,InstitutionScopeHandler>();
            services.AddScoped<CredentialSecurity>();
            services.AddScoped<CredentialWorkflow>();
            using var provider=services.BuildServiceProvider();
            using var scope=provider.CreateScope();
            var seed=scope.ServiceProvider.GetRequiredService<PermissionSeeder>();
            await seed.InitializeAsync(default);
            await seed.InitializeAsync(default);
            var admin=await con.QuerySingleAsync<string>("SELECT Id FROM dbo.AspNetUsers");
            var grants=scope.ServiceProvider.GetRequiredService<IGrants>();
            Assert.True(await grants.AllowsAsync(admin,Permissions.Users,default));
            await seed.SaveAsync(Roles.Admin,[],default);
            await seed.InitializeAsync(default);
            Assert.False(await grants.AllowsAsync(admin,Permissions.Users,default));
            var audit=scope.ServiceProvider.GetRequiredService<IAuditLogger>();
            await Task.WhenAll(Enumerable.Range(1,12).Select(async i=>{
                using var writer=provider.CreateScope();
                await writer.ServiceProvider.GetRequiredService<IAuditLogger>().WriteAsync("Concurrent","Test",i.ToString());
            }));
            Assert.Equal(12,await con.ExecuteScalarAsync<int>("SELECT COUNT(DISTINCT PreviousHash) FROM dbo.AuditLogs WHERE Action='Concurrent'"));
            Assert.Null(await audit.VerifyAuditChainAsync());
            var unit=scope.ServiceProvider.GetRequiredService<SqlDatabase>();
            await unit.BeginAsync();
            await audit.WriteAsync("MustRollback","Test");
            await unit.RollbackAsync();
            Assert.Equal(0,await con.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.AuditLogs WHERE Action='MustRollback'"));
            var users=scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var holder=new ApplicationUser{UserName="student@example.test",Email="student@example.test",FullName="Student"};
            Assert.True((await users.CreateAsync(holder)).Succeeded);
            Assert.True((await users.AddToRoleAsync(holder,Roles.Holder)).Succeeded);
            var issuer=new ApplicationUser{UserName="issuer@example.test",Email="issuer@example.test",FullName="University"};
            Assert.True((await users.CreateAsync(issuer)).Succeeded);
            Assert.True((await users.AddToRoleAsync(issuer,Roles.Issuer)).Succeeded);
            await con.ExecuteAsync("""
                INSERT dbo.Institutions(Name,RegistrationNumber,UserId,Status,AppliedAt)
                VALUES('University','U1',@Id,1,SYSUTCDATETIME())
                """,issuer);
            scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext=new DefaultHttpContext{
                User=new ClaimsPrincipal(new ClaimsIdentity(new Claim[]{
                    new(ClaimTypes.NameIdentifier,issuer.Id),new(ClaimTypes.Role,Roles.Issuer)},"test"))
            };
            await Task.WhenAll(Enumerable.Range(1,6).Select(async i=>{
                using var worker=provider.CreateScope();
                var workflow=worker.ServiceProvider.GetRequiredService<CredentialWorkflow>();
                var issued=await workflow.IssueAsync(issuer.Id,[new(){HolderEmail=holder.Email,Title="Course "+i,IssueDate=new(2020,1,1)}]);
                Assert.Equal(1,issued.Issued);
            }));
            Assert.Equal(6,await con.ExecuteScalarAsync<int>("SELECT COUNT(DISTINCT PreviousHash) FROM dbo.LedgerEntries"));
            var ledger=scope.ServiceProvider.GetRequiredService<CredentialSecurity>();
            var token=await con.QuerySingleAsync<string>("SELECT TOP 1 PublicToken FROM dbo.IssuedCredentials ORDER BY IssuedAt");
            Assert.Equal(VerificationStatus.NotFound,(await ledger.VerifyAsync("invalid")).Status);
            var verified=await ledger.VerifyAsync(token);
            Assert.Null(verified.Reason);
            Assert.Equal(VerificationStatus.Valid,verified.Status);
            await ledger.EnsureSigningKeyMatchesDatabaseAsync();
            using var differentRsa=RSA.Create(2048);
            var wrongConfig=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
                ["Signing:PrivateKeyPem"]=differentRsa.ExportPkcs8PrivateKeyPem()}).Build();
            using var wrongProvider=new SigningKeyProvider(wrongConfig,null!,null!);
            var wrongSecurity=new CredentialSecurity(unit,wrongProvider,audit);
            await Assert.ThrowsAsync<InvalidOperationException>(()=>wrongSecurity.EnsureSigningKeyMatchesDatabaseAsync());
            Assert.Equal("Revoked",await scope.ServiceProvider.GetRequiredService<CredentialWorkflow>().RevokeAsync(token,issuer.Id,"Withdrawn"));
            Assert.Equal(VerificationStatus.Revoked,(await ledger.VerifyAsync(token)).Status);
            Assert.Equal("Intact",(await ledger.AuditAsync(admin)).Status);
            await con.ExecuteAsync("UPDATE dbo.IssuedCredentials SET RevokedReason='Altered' WHERE PublicToken=@token",new{token});
            Assert.Equal(VerificationStatus.Tampered,(await ledger.VerifyAsync(token)).Status);
            Assert.Equal(7L,(await ledger.AuditAsync(admin)).FirstBrokenSequence);
            await con.ExecuteAsync("UPDATE dbo.LedgerEntries SET ActorUserId='changed' WHERE Sequence=2");
            Assert.Equal(2L,(await ledger.AuditAsync(admin)).FirstBrokenSequence);
            Assert.Null(await audit.VerifyAuditChainAsync());
            // Only the test database owner deliberately corrupts a row.
            await con.ExecuteAsync("UPDATE dbo.AuditLogs SET Outcome='Failed' WHERE Id=2");
            Assert.Equal(2L,await audit.VerifyAuditChainAsync());

        }
        finally
        {
            // The generated name contains only a constant prefix and GUID hex digits.
            await master.ExecuteAsync($"IF DB_ID(@name) IS NOT NULL DROP DATABASE [{name}]", new { name });
        }
    }
}
