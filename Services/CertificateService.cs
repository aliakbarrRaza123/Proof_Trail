using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using QRCoder;
using ProofTrail.Models;
namespace ProofTrail.Services;
public sealed class CertificateService(IConfiguration config, IWebHostEnvironment env)
{
    public string Link(string token,HttpRequest request)
    {
        var root=config["Public:BaseUrl"]?.TrimEnd('/');
        if(string.IsNullOrWhiteSpace(root))
        {
            if(!env.IsDevelopment()) throw new InvalidOperationException("Configure Public:BaseUrl.");
            root=$"{request.Scheme}://{request.Host}{request.PathBase}";
        }
        return $"{root}/verify/{token}";
    }
    public byte[] Qr(string token,HttpRequest request)
    {
        using var data=QRCodeGenerator.GenerateQrCode(Link(token,request),QRCodeGenerator.ECCLevel.Q);
        using var qr=new PngByteQRCode(data); return qr.GetGraphic(5);
    }
    public byte[] Pdf(SignedCredential c,HttpRequest request)
    {
        QuestPDF.Settings.License=LicenseType.Community;
        var qr=Qr(c.PublicToken,request); var url=Link(c.PublicToken,request);
        return Document.Create(doc=>doc.Page(page=>
        {
            page.Size(PageSizes.A4); page.Margin(42); page.DefaultTextStyle(x=>x.FontSize(11).FontColor("#25354A"));
            page.Header().Column(col=> { col.Item().Text("PROOFTRAIL / DIGITAL CREDENTIAL").FontSize(10).FontColor("#64748B"); col.Item().PaddingTop(12).Text(c.InstitutionNameSnapshot).FontSize(22).SemiBold(); });
            page.Content().PaddingVertical(36).Column(col=>
            {
                col.Spacing(14);
                col.Item().Text(c.Status==1?"REVOKED":"CERTIFICATE OF ACHIEVEMENT").FontSize(25).Bold().FontColor(c.Status==1?"#B42318":"#1D4ED8");
                col.Item().Text("This credential was issued to"); col.Item().Text(c.HolderNameSnapshot).FontSize(28).SemiBold();
                col.Item().Text(c.Title).FontSize(20); col.Item().Text($"{c.CredentialType} · {c.IssueDate:dd MMMM yyyy}");
                if(!string.IsNullOrWhiteSpace(c.Program)) col.Item().Text($"Program: {c.Program}");
                if(!string.IsNullOrWhiteSpace(c.Grade)) col.Item().Text($"Grade: {c.Grade}");
                col.Item().Text($"Credential ID: {c.DisplayId}").FontSize(9);
                if(c.Status==1) col.Item().Text($"Revoked on {c.RevokedAt:dd MMMM yyyy}. Check the verification page for current status.");
                col.Item().PaddingTop(16).LineHorizontal(1).LineColor("#CBD5E1");
                col.Item().Text($"Public verification reference: {c.PublicToken}").FontSize(9);
                col.Item().Text($"SHA-256 fingerprint: {c.PayloadHash?[..16]}   |   Signing key: {c.SigningKeyId}").FontSize(8);
                col.Item().Width(105).Image(qr);
                col.Item().Text($"Verify at {url}").FontSize(8);
            });
            page.Footer().Text("Digitally signed · Verify online for the current status. A printed copy does not prove current validity.").FontSize(8).FontColor("#64748B");
        })).GeneratePdf();
    }
}
