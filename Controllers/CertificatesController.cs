using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProofTrail.Models;
using ProofTrail.Services;
namespace ProofTrail.Controllers;
[Authorize(Roles="Admin,Issuer,Holder")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public class CertificatesController(IAuthorizationService auth, CredentialSecurity security, CertificateService certificates, IAuditLogger audit) : Controller
{
    [HttpGet]
    [HasPermission(Permissions.Download)]
    public async Task<IActionResult> Download(string token)
    {
        var verification=await security.VerifyAsync(token,HttpContext.RequestAborted);
        var c=verification.Credential;
        if(c==null) return NotFound();
        if(!(await auth.AuthorizeAsync(User,c,new InstitutionScopeRequirement())).Succeeded)
        {
            await audit.WriteAsync("DownloadDenied","Credential",c.Id.ToString(),outcome:"Denied",institutionId:c.InstitutionId);
            return NotFound();
        }
        if(verification.Status==VerificationStatus.Tampered) return Conflict("Certificate integrity check failed. Download unavailable.");
        var bytes=certificates.Pdf(c,Request);
        await audit.WriteAsync("CertificateDownloaded","Credential",c.Id.ToString(),institutionId:c.InstitutionId);
        return File(bytes,"application/pdf",$"ProofTrail-{token[..12]}.pdf");
    }
}
