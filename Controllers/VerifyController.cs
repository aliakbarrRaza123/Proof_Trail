using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ProofTrail.Services;
using ProofTrail.ViewModels;
namespace ProofTrail.Controllers;
[AllowAnonymous, EnableRateLimiting("verify")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public class VerifyController(IAuditLogger audit, ICredentialVerificationService verification, CertificateService certificates) : Controller
{
    [HttpGet] public async Task<IActionResult> Index(string? id) => View(await FindAsync(id));
    [HttpGet] public async Task<IActionResult> Lookup(string? id) => PartialView("_LookupResult",await FindAsync(id));
    [HttpGet] public async Task<IActionResult> Qr(string id)
    {
        var result=await SampleAsync(id);
        if(result.Credential==null) return NotFound();
        return File(certificates.Qr(id,Request),"image/png");
    }
    private async Task<ProofTrail.Models.VerificationResult> SampleAsync(string id)
    {
        var result=await verification.VerifyAsync(id,HttpContext.RequestAborted);
        if(Random.Shared.Next(10)==0)
            await audit.WriteAsync("PublicVerification","Credential",result.Credential?.Id.ToString(),
                new{status=result.Status.ToString()},outcome:result.Status is ProofTrail.Models.VerificationStatus.Tampered or ProofTrail.Models.VerificationStatus.NotFound?"Failed":"Success",
                institutionId:result.Credential?.InstitutionId);
        return result;
    }
    private async Task<VerifyCredentialViewModel> FindAsync(string? id)
    {
        if(string.IsNullOrWhiteSpace(id)) return new(null,null,null);
        id=id.Trim();
        if(!CredentialCryptography.IsToken(id)) { await SampleAsync(id); return new(null,null,"Enter the 64-character verification reference from your certificate.",ProofTrail.Models.VerificationStatus.NotFound); }
        var result=await SampleAsync(id); var c=result.Credential;
        // Never pass the internal data record to a public view, including when integrity fails.
        var publicRecord=c==null || result.Status==ProofTrail.Models.VerificationStatus.Tampered ? null :
            new PublicCredential(c.PublicToken,c.DisplayId,c.Title,c.InstitutionNameSnapshot,c.HolderNameSnapshot,c.CredentialType,c.IssueDate,c.RevokedAt,c.PayloadHash![..16],result.Sequence,c.SigningKeyId,c.RevokedReason);
        return new(id,publicRecord,result.Status==ProofTrail.Models.VerificationStatus.NotFound?"No credential matches this reference.":null,result.Status,result.Reason);
    }
}
