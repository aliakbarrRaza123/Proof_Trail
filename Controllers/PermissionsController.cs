using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProofTrail.Models;
using ProofTrail.Data;
namespace ProofTrail.Controllers;
[Authorize(Roles=Roles.Admin), Route("Admin/Permissions")]
public class PermissionsController(PermissionSeeder service) : Controller
{
    [HttpGet] public async Task<IActionResult> Index() => View(await service.ListAsync());
    [HttpPost] public async Task<IActionResult> Save(string role,string[] values,CancellationToken ct)
    {
        if(!ModelState.IsValid || !Permissions.Defaults.TryGetValue(role,out var allowed) ||
            values.Except(allowed).Any()) return BadRequest();
        await service.SaveAsync(role,values,ct);
        TempData["Success"]="Permissions saved.";
        return RedirectToAction(nameof(Index));
    }
}
