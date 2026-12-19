using ProofTrail.Middleware;
using Microsoft.AspNetCore.Authorization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ProofTrail.IdentityStores;
using ProofTrail.Repositories;
using ProofTrail.Data;
using ProofTrail.Models;
using ProofTrail.Services;
using ProofTrail.Hubs;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddScoped<SqlDatabase>();
builder.Services.AddScoped<PermissionSeeder>();
builder.Services.AddScoped<AccountAdministration>();
builder.Services.AddScoped<IGrants,Grants>();
builder.Services.AddSingleton<IAuthorizationPolicyProvider,PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler,PermissionAuthorizationHandler>();
builder.Services.AddSingleton<IAuthorizationHandler,InstitutionScopeHandler>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ISigningKeyProvider, SigningKeyProvider>();
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler,AuthorizationAudit>();
builder.Services.AddScoped<IAuditLogger, AuditLogger>();
builder.Services.AddScoped<CredentialSecurity>();
builder.Services.AddScoped<ICredentialVerificationService>(sp=>sp.GetRequiredService<CredentialSecurity>());
builder.Services.AddScoped<CredentialWorkflow>();
builder.Services.AddScoped<CertificateService>();
builder.Services.AddRateLimiter(options => {
    options.RejectionStatusCode=429;
    options.OnRejected=async (rejected,ct)=>{
        rejected.HttpContext.Response.Headers.RetryAfter="60";
        await rejected.HttpContext.Response.WriteAsync("Too many requests. Please try again in one minute.",ct);
    };
    options.AddPolicy("login",context=>HttpMethods.IsPost(context.Request.Method)
        ? RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString()??"unknown",
            _=>new FixedWindowRateLimiterOptions{PermitLimit=5,Window=TimeSpan.FromMinutes(1),QueueLimit=0})
        : RateLimitPartition.GetNoLimiter("form"));
    options.AddPolicy("verify", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _=>new FixedWindowRateLimiterOptions { PermitLimit=30,Window=TimeSpan.FromMinutes(1),QueueLimit=0 }));
});
builder.Services.Configure<ForwardedHeadersOptions>(options => {
    options.ForwardedHeaders=ForwardedHeaders.XForwardedFor|ForwardedHeaders.XForwardedProto;
    // IIS integration handles its trusted forwarder. Never trust arbitrary X-Forwarded-For.
    foreach(var value in builder.Configuration.GetSection("Proxy:KnownProxies").Get<string[]>() ?? [])
        options.KnownProxies.Add(System.Net.IPAddress.Parse(value));
});
builder.Services.AddSingleton(EntityMaps.Institutions);
builder.Services.AddSingleton(EntityMaps.Notifications);
builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddSignalR();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<DashboardCacheVersion>();
builder.Services.AddScoped<IDashboardCountsService, DashboardCountsService>();
// In-memory session is separate from IMemoryCache and Identity authentication.
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o => {
    o.IdleTimeout = TimeSpan.FromMinutes(30);
    o.Cookie.Name = ".ProofTrail.Session";
    o.Cookie.HttpOnly = true;
    o.Cookie.IsEssential = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});
builder.Services.AddScoped<IInstitutionRepository, InstitutionRepository>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<ICredentialRepository, CredentialRepository>();
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(o => {
    o.User.RequireUniqueEmail = true;
    o.Password.RequiredLength = 8;
    o.Lockout.MaxFailedAccessAttempts = 5;
    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
}).AddUserStore<DapperUserStore>().AddRoleStore<DapperRoleStore>().AddDefaultTokenProviders();
builder.Services.ConfigureApplicationCookie(o => {
    o.LoginPath = "/Identity/Account/Login";
    o.AccessDeniedPath = "/Identity/Account/AccessDenied";
    o.Cookie.HttpOnly = true;
    o.ExpireTimeSpan = TimeSpan.FromHours(2);
    o.SlidingExpiration = true;
});
builder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddRazorPages();
var app = builder.Build();
if(SigningKeySetup.Handle(args,app)) return;
if(args.Contains("--migrate-only") || app.Configuration.GetValue("Database:AutoMigrate",app.Environment.IsDevelopment()))
{
    await using var scope=app.Services.CreateAsyncScope();
    await DatabaseSetup.InitializeAsync(scope.ServiceProvider.GetRequiredService<SqlDatabase>(),
        app.Lifetime.ApplicationStopping, createIfMissing:app.Environment.IsDevelopment());
    if(args.Contains("--migrate-only")) return;
}
var signing=app.Services.GetRequiredService<ISigningKeyProvider>();
if(!app.Environment.IsDevelopment()) {
    if(!Uri.TryCreate(app.Configuration["Public:BaseUrl"],UriKind.Absolute,out var publicUrl) || publicUrl.Scheme!="https" || !string.IsNullOrEmpty(publicUrl.Query) || !string.IsNullOrEmpty(publicUrl.Fragment))
        throw new InvalidOperationException("Public:BaseUrl must be an absolute HTTPS URL without query or fragment.");
}
app.UseForwardedHeaders();
app.UseMiddleware<RequestLogMiddleware>();
if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/Home/Error"); app.UseHsts(); app.UseHttpsRedirection(); }
app.UseSecurityHeaders();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllerRoute("verification","verify/{id:length(64)}",new{controller="Verify",action="Index"});
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.MapGet("/.well-known/prooftrail-public-key",()=>Results.Text(signing.PublicKeyPem,"application/x-pem-file")).AllowAnonymous();
app.MapRazorPages();
app.MapHub<NotificationHub>("/hubs/notifications");
using (var scope = app.Services.CreateScope()) {
    await scope.ServiceProvider.GetRequiredService<CredentialSecurity>().EnsureSigningKeyMatchesDatabaseAsync();
    await scope.ServiceProvider.GetRequiredService<PermissionSeeder>().InitializeAsync(app.Lifetime.ApplicationStopping);
}
app.Run();
public partial class Program { }
