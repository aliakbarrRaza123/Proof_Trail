using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using ProofTrail.Middleware;
using Xunit;
namespace ProofTrail.Tests;
public class MiddlewareTests
{
    [Fact] public void PathContainsNoReferenceOrQuery()
    {
        var http=new DefaultHttpContext();
        http.Request.Path="/verify/secret";
        http.Request.QueryString=new("?password=hidden");
        http.SetEndpoint(new Endpoint(null,new EndpointMetadataCollection(
            new ControllerActionDescriptor{ControllerName="Verify",ActionName="Index"}),"verify"));
        Assert.Equal("/Verify/Index",RequestSecurity.SafePath(http));
    }
}
