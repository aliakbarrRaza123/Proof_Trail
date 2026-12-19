using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using ProofTrail.Models;
using ProofTrail.Services;
using Xunit;
namespace ProofTrail.Tests;
public class CertificateTests
{
    private sealed class EnvironmentFake : IWebHostEnvironment
    {
        public string EnvironmentName {get;set;}="Development";
        public string ApplicationName {get;set;}="ProofTrail";
        public string WebRootPath {get;set;}="";
        public IFileProvider WebRootFileProvider {get;set;}=new NullFileProvider();
        public string ContentRootPath {get;set;}="";
        public IFileProvider ContentRootFileProvider {get;set;}=new NullFileProvider();
    }
    [Theory][InlineData(0)][InlineData(1)]
    public void GeneratesPdfAndQrWithPublicLink(int status)
    {
        var service=new CertificateService(new ConfigurationBuilder().Build(),new EnvironmentFake());
        var context=new DefaultHttpContext();context.Request.Scheme="https";context.Request.Host=new("example.test");
        var token=new string('a',64);
        Assert.Equal("https://example.test/verify/"+token,service.Link(token,context.Request));
        var c=new SignedCredential{Id=Guid.NewGuid(),PublicToken=token,Title="Bachelor of Software Engineering",HolderNameSnapshot="Ali Akbar Raza",
            InstitutionNameSnapshot="University of the Punjab",IssueDate=new(2026,1,2),PayloadHash=new string('b',64),SigningKeyId=Guid.NewGuid(),Status=status,RevokedAt=status==1?DateTime.UtcNow:null};
        var pdf=service.Pdf(c,context.Request);Assert.Equal("%PDF",System.Text.Encoding.ASCII.GetString(pdf[..4]));
        var qr=service.Qr(token,context.Request);Assert.Equal(new byte[]{137,80,78,71,13,10,26,10},qr[..8]);
    }
}
