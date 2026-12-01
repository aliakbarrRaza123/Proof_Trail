using System.Security.Claims;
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
    IDashboardCountsService countsCache, SqlDatabase database, INotificationService notifications) : Controller
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var registeredInstitutions = await institutions.GetAllAsync();
        var counts = await countsCache.GetAsync();
        return View(new AdminViewModel {
            Institutions = registeredInstitutions,
            UserCount = counts.Total, HolderCount = counts.Holders, NewTodayCount = counts.NewToday
        });
    }

    [HttpGet]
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
    public async Task<IActionResult> SearchUsers(string? search)
    {
        await HttpContext.Session.LoadAsync();
        search = AdminSearchSession.Normalize(search);
        AdminSearchSession.Save(HttpContext.Session, UserId, search);
        return PartialView("_UsersTable", await users.SearchAsync(search));
    }

    [HttpPost]
    public async Task<IActionResult> DecideInstitution(int id, ApprovalStatus status)
    {
        if (!ModelState.IsValid || id <= 0 || status is not (ApprovalStatus.Approved or ApprovalStatus.Rejected))
            return BadRequest("Choose a valid institution and decision.");

        string recipient;
        await database.BeginAsync();
        try
        {
            var institution = await institutions.GetByIdAsync(id);
            if (institution == null || !await institutions.DecideAsync(id, status))
                return Conflict("This application is no longer pending. Reload to see its current status.");
            recipient = institution.UserId;
            await notifications.QueueAsync(recipient, $"Institution application {status.ToString().ToLowerInvariant()}",
                $"Your application for {institution.Name} has been {status.ToString().ToLowerInvariant()}.", "/Issuer/Index");
            await database.CommitAsync();
        }
        finally { await database.RollbackAsync(); }
        await notifications.PublishAsync([recipient]);
        return Json(new { status = status.ToString() });
    }
}
