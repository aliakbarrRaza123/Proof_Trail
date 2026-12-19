using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ProofTrail.Models;
using ProofTrail.Data;
using ProofTrail.Services;
using ProofTrail.Repositories;
using ProofTrail.ViewModels;

namespace ProofTrail.Controllers;

[Authorize(Roles = Roles.Issuer)]
public class IssuerController(
    IInstitutionRepository institutions,
    ICredentialRepository credentials,
    SqlDatabase database, IAuthorizationService auth, CredentialSecurity security, CredentialWorkflow workflow, IAuditLogger audit) : Controller
{
    [HttpGet]
    [HasPermission(Permissions.View)]
    public async Task<IActionResult> Index(string? search = null, int page = 1)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var institution = await institutions.GetByUserAsync(userId);
        if (institution == null || !(await auth.AuthorizeAsync(User,institution,new InstitutionScopeRequirement())).Succeeded) return NotFound();

        return View(new IssuerDashboardViewModel(institution, await credentials.GetForIssuerAsync(userId, search, page), new()) { Search = search, Page = Math.Clamp(page,1,100000), Total = await credentials.CountForIssuerAsync(userId,search) });
    }

    [HttpGet]
    [HasPermission(Permissions.Manage)]
    public async Task<IActionResult> Edit()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var institution = await institutions.GetByUserAsync(userId);
        if (institution == null || !(await auth.AuthorizeAsync(User,institution,new InstitutionScopeRequirement())).Succeeded) return NotFound();

        return View(new EditInstitutionInput { OfficialWebsite = institution.OfficialWebsite });
    }

    [HttpPost]
    [HasPermission(Permissions.Manage)]
    public async Task<IActionResult> Edit(EditInstitutionInput input)
    {
        if (!ModelState.IsValid) return View(input);

        var website = input.OfficialWebsite!.Trim();
        if (!Uri.TryCreate(website, UriKind.Absolute, out var url)
            || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrWhiteSpace(url.Host))
        {
            ModelState.AddModelError(nameof(input.OfficialWebsite), "Enter an official website starting with https:// or http://.");
            return View(input);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        await database.BeginAsync();
        try
        {
            var current=await institutions.GetByUserAsync(userId);
            if(current==null || !await institutions.UpdateWebsiteAsync(userId,website)) return NotFound();
            await audit.WriteAsync("InstitutionUpdated","Institution",current.Id.ToString());
            await database.CommitAsync();
        }
        finally { await database.RollbackAsync(); }

        TempData["Success"] = "Institution profile updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [HasPermission(Permissions.Issue)]
    public async Task<IActionResult> Issue([Bind(Prefix = "Issue")] IssueCredentialInput input)
    {
        var userId=User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var institution=await institutions.GetByUserAsync(userId);
        if(institution==null || !(await auth.AuthorizeAsync(User,institution,new InstitutionScopeRequirement(true))).Succeeded) return NotFound();
        if(ModelState.IsValid)
        {
            var result=await workflow.IssueAsync(userId,[input]);
            if(result.Errors.Count==0) { TempData["Success"]="Credential signed and issued."; return RedirectToAction(nameof(Index)); }
            foreach(var error in result.Errors) ModelState.AddModelError("",error.Reason);
        }
        var canView=(await auth.AuthorizeAsync(User,Permissions.View)).Succeeded;
        return View("Index",new IssuerDashboardViewModel(institution,canView?await credentials.GetForIssuerAsync(userId):[],input)
            { Total=canView?await credentials.CountForIssuerAsync(userId):0 });
    }
    [HttpGet]
    [HasPermission(Permissions.Bulk)]
    public IActionResult CsvTemplate() => File(System.Text.Encoding.UTF8.GetBytes(string.Join(",",CredentialCsv.Headers)+"\r\n"),"text/csv","credential-template.csv");
    [HttpPost, RequestSizeLimit(2_200_000)]
    [HasPermission(Permissions.Bulk)]
    public async Task<IActionResult> Bulk(IFormFile? file)
    {
        List<BulkError> errors=[]; int count=0;
        if(file==null || file.Length==0 || file.Length>2*1024*1024 || !Path.GetExtension(file.FileName).Equals(".csv",StringComparison.OrdinalIgnoreCase))
            errors.Add(new(0,"Upload a UTF-8 .csv file, up to 2 MB."));
        else
        {
            using var stream=file.OpenReadStream(); var parsed=CredentialCsv.Parse(stream); errors=parsed.Errors; count=parsed.Rows.Count;
            if(errors.Count==0)
            {
                var result=await workflow.IssueAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!,parsed.Rows,true);
                if(result.Errors.Count==0) { TempData["Success"]=$"{result.Issued} credentials signed and issued."; return RedirectToAction(nameof(Index)); }
                return View("BulkErrors",result.Errors);
            }
        }
        await audit.WriteAsync("BulkRejected","Credential",details:new{count,errors=errors.Count},outcome:"Failed");
        return View("BulkErrors",errors);
    }
    [HttpPost]
    [HasPermission(Permissions.Revoke)]
    public async Task<IActionResult> Revoke(string token,string reason)
    {
        var credential=await security.FindAsync(token);
        if(credential==null) return NotFound();
        if(!(await auth.AuthorizeAsync(User,credential,new InstitutionScopeRequirement(true))).Succeeded)
        {
            await audit.WriteAsync("RevokeDenied","Credential",credential.Id.ToString(),outcome:"Denied",institutionId:credential.InstitutionId);
            return NotFound();
        }
        var result=await workflow.RevokeAsync(token,User.FindFirstValue(ClaimTypes.NameIdentifier)!,reason);
        if(result=="NotFound") return NotFound();
        TempData[result=="Revoked" ? "Success" : "Error"]=result switch {
            "Revoked"=>"Credential permanently revoked.", "Conflict"=>"This credential has already been revoked.",
            "Unapproved"=>PermissionAuthorizationHandler.ApprovalMessage, "Tampered"=>"Integrity check failed. Ask an administrator to investigate.", _=>"Enter a reason between 1 and 300 characters." };
        return RedirectToAction(nameof(Index));
    }
}
