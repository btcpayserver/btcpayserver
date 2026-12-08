using BTCPayServer.Security.Greenfield;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Xunit;

namespace BTCPayServer.Tests;

public class APIKeyPathPolicyTests
{
    [Theory]
    [InlineData("ALLOW GET /invoices\nDENY * /**\nDEFAULT ALLOW", "GET", "/invoices", true)]
    [InlineData("DENY * /**\nALLOW GET /invoices\nDEFAULT ALLOW", "GET", "/invoices", false)]
    [InlineData("DENY POST /invoices\nALLOW GET /invoices\nDEFAULT DENY", "GET", "/invoices", true)]
    [InlineData("ALLOW GET /invoices\nDEFAULT DENY", "HEAD", "/invoices", false)]
    [InlineData("ALLOW GET,HEAD /invoices\nDEFAULT DENY", "HEAD", "/invoices", true)]
    [InlineData("ALLOW * /invoices\nDEFAULT DENY", "DELETE", "/invoices", true)]
    [InlineData("ALLOW GET /invoices\nDEFAULT DENY", "GET", "/INVOICES/", true)]
    [InlineData("ALLOW GET /invoices\nDEFAULT DENY", "GET", "/invoices/123", false)]
    [InlineData("ALLOW GET /invoices/**\nDEFAULT DENY", "GET", "/invoices", true)]
    [InlineData("ALLOW GET /invoices/**\nDEFAULT DENY", "GET", "/invoices/123/status", true)]
    [InlineData("ALLOW GET /invoices/**\nDEFAULT DENY", "GET", "/invoices-other", false)]
    [InlineData("ALLOW GET /stores/*/invoices/**\nDEFAULT DENY", "GET", "/stores/abc/invoices/123", true)]
    [InlineData("ALLOW GET /stores/*/invoices/**\nDEFAULT DENY", "GET", "/stores/abc/def/invoices", false)]
    [InlineData("ALLOW GET /stores/*/invoices/**\nDEFAULT DENY", "GET", "/stores/invoices", false)]
    [InlineData("ALLOW GET /\nDEFAULT DENY", "GET", "/", true)]
    [InlineData("ALLOW GET /**\nDEFAULT DENY", "GET", "/", true)]
    [InlineData("\r\nALLOW GET /invoices\r\n\r\nDEFAULT DENY\r\n", "GET", "/invoices", true)]
    public void EvaluatesOrderedMethodAndPathRules(string text, string method, string path, bool allowed)
    {
        Assert.True(APIKeyPathPolicy.TryParse(text, out var policy, out var error), error);
        Assert.Equal(allowed, policy.Allows(method, path));
    }

    [Theory]
    [InlineData("DENY * /stores/store1/invoices/**\nDEFAULT ALLOW", false)]
    [InlineData("DENY * /invoices/**\nDEFAULT ALLOW", false)]
    [InlineData("ALLOW GET /stores/store1/invoices/**\nDEFAULT DENY", true)]
    [InlineData("ALLOW GET /invoices/**\nDEFAULT DENY", true)]
    [InlineData("DENY * /stores/store2/invoices/**\nDEFAULT ALLOW", true)]
    [InlineData("DENY POST /stores/store1/invoices/**\nDEFAULT ALLOW", true)]
    [InlineData("ALLOW GET /invoices/123\nDENY * /stores/store1/invoices/**\nDEFAULT DENY", true)]
    [InlineData("DENY * /stores/store1/invoices/**\nALLOW GET /invoices/123\nDEFAULT ALLOW", false)]
    [InlineData("ALLOW GET /stores/store1/invoices/123\nDENY * /invoices/**\nDEFAULT DENY", true)]
    [InlineData("DENY * /invoices/**\nALLOW GET /stores/store1/invoices/123\nDEFAULT ALLOW", false)]
    public void FirstMatchingRuleAcrossAllAliasesWins(string text, bool allowed)
    {
        Assert.True(APIKeyPathPolicy.TryParse(text, out var policy, out var error), error);
        string[] paths = ["/invoices/123", "/stores/store1/invoices/123"];
        Assert.Equal(allowed, policy.Allows("GET", paths));
        Assert.Equal(allowed, policy.Allows("GET", new[] { paths[1], paths[0] }));
    }

    [Theory]
    [InlineData("post")]
    [InlineData("PoSt")]
    [InlineData("put")]
    [InlineData("pAtCh")]
    [InlineData("delete")]
    public void RequestMethodsAreMatchedCaseInsensitively(string method)
    {
        Assert.True(APIKeyPathPolicy.TryParse("ALLOW POST,PUT,PATCH,DELETE /api/v1/**\nDEFAULT DENY", out var allowPolicy, out _));
        Assert.True(allowPolicy.Allows(method, "/api/v1/invoices"));
        Assert.True(APIKeyPathPolicy.TryParse("DENY POST,PUT,PATCH,DELETE /api/v1/**\nDEFAULT ALLOW", out var denyPolicy, out _));
        Assert.False(denyPolicy.Allows(method, "/api/v1/invoices"));
        Assert.True(denyPolicy.Allows(method, "/other"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("POST ")]
    [InlineData("PÖST")]
    [InlineData("poſt")]
    [InlineData("GET\n")]
    public void MalformedMethodsFailClosed(string method)
    {
        foreach (var fallback in new[] { "DEFAULT ALLOW", "ALLOW * /**\nDEFAULT DENY" })
        {
            Assert.True(APIKeyPathPolicy.TryParse($"DENY POST,PUT,PATCH,DELETE /api/v1/**\n{fallback}", out var policy, out _));
            Assert.False(policy.Allows(method, "/api/v1/invoices"));
            Assert.False(policy.Allows(method, "/other"));
        }
    }

    [Theory]
    [InlineData("POST", false)]
    [InlineData("post", false)]
    [InlineData("PoSt", false)]
    [InlineData("GET", true)]
    [InlineData("get", true)]
    [InlineData("gEt", true)]
    public void RequestMethodsCannotBypassMethodSpecificDeny(string method, bool allowed)
    {
        Assert.True(APIKeyPathPolicy.TryParse("DENY POST /api/v1/**\nDEFAULT ALLOW", out var policy, out _));
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = "/api/v1/invoices";
        Assert.Equal(allowed, policy.Allows(context.Request));
    }

    [Theory]
    [InlineData("ALLOW GET /invoices", 1)]
    [InlineData("DEFAULT YES", 1)]
    [InlineData("DEFAULT DENY\nALLOW GET /invoices", 2)]
    [InlineData("ALLOW GET /invoices\nALLOW /stores\nDEFAULT DENY", 2)]
    [InlineData("ALLOW get /invoices\nDEFAULT DENY", 1)]
    [InlineData("ALLOW *,GET /invoices\nDEFAULT DENY", 1)]
    [InlineData("ALLOW GET invoices\nDEFAULT DENY", 1)]
    [InlineData("ALLOW GET /invoice*\nDEFAULT DENY", 1)]
    [InlineData("ALLOW GET /**/invoices\nDEFAULT DENY", 1)]
    public void RejectsWholePolicyWithLineNumber(string text, int line)
    {
        Assert.False(APIKeyPathPolicy.TryParse(text, out var policy, out var error));
        Assert.Null(policy);
        Assert.StartsWith($"Line {line}:", error);
    }

    [Theory]
    [InlineData("/stores//invoices")]
    [InlineData("/stores/./invoices")]
    [InlineData("/stores/../invoices")]
    [InlineData("/stores\\invoices")]
    [InlineData("/stores/%2Finvoices")]
    [InlineData("/stores/%5cinvoices")]
    [InlineData("/stores/%2E%2e/invoices")]
    [InlineData("/stores/%252finvoices")]
    [InlineData("/stores/\0/invoices")]
    public void AmbiguousPathsFailClosedEvenWithDefaultAllow(string path)
    {
        Assert.True(APIKeyPathPolicy.TryParse("DEFAULT ALLOW", out var policy, out _));
        Assert.False(policy.Allows("GET", path));
        Assert.False(policy.Allows("GET", new[] { "/safe", path }));
    }

    [Theory]
    [InlineData("/api/../api/invoices")]
    [InlineData("/api/%2finvoices")]
    [InlineData("/api/%252finvoices")]
    [InlineData("http://merchant.example/api/../api/invoices")]
    [InlineData("http://merchant.example/api/%2finvoices")]
    [InlineData("http://merchant.example/api/%252finvoices")]
    public void NormalizedRequestCannotHideAmbiguousOriginalPath(string rawTarget)
    {
        Assert.True(APIKeyPathPolicy.TryParse("ALLOW GET /api/invoices\nDEFAULT DENY", out var policy, out _));
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/api/invoices";
        context.Features.Get<IHttpRequestFeature>().RawTarget = rawTarget;
        Assert.False(policy.Allows(context.Request));
        Assert.False(policy.Allows(context.Request, ["/api/invoices"]));
    }

    [Theory]
    [InlineData("http://merchant.example/api/invoices?next=/denied", "/api/invoices")]
    [InlineData("https://merchant.example/api/invoices", "/api/invoices")]
    [InlineData("http://merchant.example?next=/denied", "/")]
    public void AbsoluteFormTargetsDoNotTreatAuthorityAsPartOfPath(string rawTarget, string path)
    {
        Assert.True(APIKeyPathPolicy.TryParse($"ALLOW GET {path}\nDEFAULT DENY", out var policy, out _));
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = path;
        context.Features.Get<IHttpRequestFeature>().RawTarget = rawTarget;
        Assert.True(policy.Allows(context.Request));
    }
}
