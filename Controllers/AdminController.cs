using System.Security.Claims;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProofTrail.Data;
using ProofTrail.Models;
using ProofTrail.Repositories;
using ProofTrail.Services;
using ProofTrail.ViewModels;

namespace ProofTrail.Controllers;

[Authorize(Roles = Roles.Admin)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AdminController(IInstitutionRepository institutions, IUserRepository users,
    IDashboardCountsService countsCache, SqlDatabase database, INotificationService notifications, CredentialSecurity security, IAuditLogger audit) : Controller
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        ViewBag.Credentials = await (await database.OpenAsync()).ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.IssuedCredentials");
        ViewBag.Revoked = await (await database.OpenAsync()).ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.IssuedCredentials WHERE Status=1");
        ViewBag.LastAudit = await (await database.OpenAsync()).QuerySingleOrDefaultAsync<string>("SELECT TOP(1) Status FROM dbo.LedgerAudits ORDER BY Id DESC") ?? "Not run yet";
        var registeredInstitutions = await institutions.GetAllAsync();
        var counts = await countsCache.GetAsync();
        return View(new AdminViewModel {
            Institutions = registeredInstitutions,
            UserCount = counts.Total, HolderCount = counts.Holders, NewTodayCount = counts.NewToday
        });
    }

    [HttpGet]
    [HasPermission(Permissions.Users)]
    public async Task<IActionResult> Users(string? search)
    {
        await HttpContext.Session.LoadAsync();
        if (Request.Query.ContainsKey("search")) AdminSearchSession.Save(HttpContext.Session, UserId, search);
        search = AdminSearchSession.Read(HttpContext.Session, UserId);
        ViewData["Search"] = search;
        return View(await users.SearchAsync(search));
    }

    // POST because this request also saves a session preference. Antiforgery is global.
    [HttpPost]
    [HasPermission(Permissions.Users)]
    public async Task<IActionResult> SearchUsers(string? search)
    {
        await HttpContext.Session.LoadAsync();
        search = AdminSearchSession.Normalize(search);
        AdminSearchSession.Save(HttpContext.Session, UserId, search);
        return PartialView("_UsersTable", await users.SearchAsync(search));
    }

    [HttpPost]
    [HasPermission(Permissions.Approve)]
    public async Task<IActionResult> DecideInstitution(int id, ApprovalStatus status)
    {
        if (!ModelState.IsValid || id <= 0 || status is not (ApprovalStatus.Approved or ApprovalStatus.Rejected))
            return BadRequest("Choose a valid institution and decision.");

        string recipient;
        await database.BeginAsync();
        try
        {
            await security.LockAsync();
            var institution = await institutions.GetByIdAsync(id);
            if (institution == null || !await institutions.DecideAsync(id, status))
                return Conflict("This application is no longer pending. Reload to see its current status.");
            recipient = institution.UserId;
            await audit.WriteAsync(status==ApprovalStatus.Approved?"InstitutionApproved":"InstitutionRejected","Institution",id.ToString());
            await notifications.QueueAsync(recipient, $"Institution application {status.ToString().ToLowerInvariant()}",
                $"Your application for {institution.Name} has been {status.ToString().ToLowerInvariant()}.", "/Issuer/Index");
            await database.CommitAsync();
        }
        finally { await database.RollbackAsync(); }
        await notifications.PublishAsync([recipient]);
        return Json(new { status = status.ToString() });
    }
    [HttpGet]
    [HasPermission(Permissions.Ledger)]
    public async Task<IActionResult> Ledger() => View(await (await database.OpenAsync()).QuerySingleOrDefaultAsync<LedgerAudit>("SELECT TOP(1) * FROM dbo.LedgerAudits ORDER BY Id DESC"));
    [HttpPost]
    [HasPermission(Permissions.Ledger)]
    public async Task<IActionResult> RunAudit(CancellationToken ct)
    {
        var result=await security.AuditAsync(UserId,ct);
        TempData[result.Status=="Intact"?"Success":"Error"]=$"Ledger audit: {result.Status}. Checked {result.EntriesChecked} entries.";
        return RedirectToAction(nameof(Ledger));
    }
    [HttpGet]
    [HasPermission(Permissions.Logs)]
    public async Task<IActionResult> Logs(string? actionFilter,string? actor,DateTime? from,DateTime? to,string? outcome,CancellationToken ct,int page=1)
    {
        if(!ModelState.IsValid || from>to || to?.Date==DateTime.MaxValue.Date ||
            actor?.Length>256 || actionFilter?.Length>80 || outcome is not (null or "Success" or "Failed" or "Denied")) return BadRequest();
        page=Math.Clamp(page,1,100000);
        var rows=(await (await database.OpenAsync(ct)).QueryAsync<AuditLog>(new CommandDefinition("""
            SELECT * FROM dbo.AuditLogs
            WHERE (@actionFilter IS NULL OR Action=@actionFilter) AND (@actor IS NULL OR CHARINDEX(@actor,ActorEmail)>0 OR ActorUserId=@actor) AND (@outcome IS NULL OR Outcome=@outcome)
            AND (@from IS NULL OR TimestampUtc>=@from) AND (@until IS NULL OR TimestampUtc<@until)
            ORDER BY TimestampUtc DESC,Id DESC OFFSET @offset ROWS FETCH NEXT 25 ROWS ONLY
            """,new{actionFilter=string.IsNullOrWhiteSpace(actionFilter)?null:actionFilter,actor=string.IsNullOrWhiteSpace(actor)?null:actor,
                from,outcome,until=to?.Date.AddDays(1),offset=(page-1)*25},cancellationToken:ct))).ToList();
        return View(new LogPage(rows,page,actionFilter,actor,from,to,outcome));
    }
    [HttpPost,HasPermission(Permissions.Logs)]
    public async Task<IActionResult> VerifyAuditChain(CancellationToken ct)
    {
        var broken=await audit.VerifyAuditChainAsync(ct);
        TempData[broken==null?"Success":"Error"]=broken==null?"Audit chain intact.":$"First broken audit row: {broken}";
        return RedirectToAction(nameof(Logs));
    }
    [HttpGet]
    [HasPermission(Permissions.Browse)]
    public async Task<IActionResult> Credentials(string? search,int page=1)
    {
        page=Math.Clamp(page,1,100000); ViewBag.Search=search; ViewBag.Page=page;
        return View((await (await database.OpenAsync()).QueryAsync<CredentialListItem>("""
            SELECT c.PublicToken,c.Title,c.CredentialType,c.Status,c.RevokedReason,c.IssuedAt,
                i.Name AS InstitutionName,u.FullName AS HolderName FROM dbo.IssuedCredentials c
            JOIN dbo.Institutions i ON i.Id=c.InstitutionId JOIN dbo.AspNetUsers u ON u.Id=c.HolderUserId
            WHERE @search IS NULL OR CHARINDEX(@search,c.Title)>0 OR CHARINDEX(@search,u.FullName)>0 OR CHARINDEX(@search,i.Name)>0
            ORDER BY c.IssuedAt DESC,c.Id OFFSET @offset ROWS FETCH NEXT 20 ROWS ONLY
            """,new{search=string.IsNullOrWhiteSpace(search)?null:search.Trim(),offset=(page-1)*20})).ToList());
    }

    [HttpPost, HasPermission(Permissions.Users)]
    public async Task<IActionResult> Unlock(string id,[FromServices] AccountAdministration service)
    {
        if(!ModelState.IsValid || id.Length>128 || !await service.UnlockAsync(id)) return BadRequest();
        return RedirectToAction(nameof(Users));
    }
}
