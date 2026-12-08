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
    [InlineData("GET")]
    [InlineData("get")]
    [InlineData("gEt")]
    [InlineData("POST")]
    [InlineData("post")]
    [InlineData("PoSt")]
    [InlineData("put")]
    [InlineData("pAtCh")]
    [InlineData("delete")]
    public void RequestMethodsAreMatchedCaseInsensitively(string method)
    {
        Assert.True(APIKeyPathPolicy.TryParse("ALLOW GET,POST,PUT,PATCH,DELETE /api/v1/**\nDEFAULT DENY", out var allowPolicy, out _));
        Assert.True(APIKeyPathPolicy.TryParse("DENY GET,POST,PUT,PATCH,DELETE /api/v1/**\nDEFAULT ALLOW", out var denyPolicy, out _));
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = "/api/v1/invoices";
        Assert.True(allowPolicy.Allows(method, context.Request.Path));
        Assert.True(allowPolicy.Allows(context.Request));
        Assert.False(denyPolicy.Allows(method, context.Request.Path));
        Assert.False(denyPolicy.Allows(context.Request));
        context.Request.Path = "/other";
        Assert.False(allowPolicy.Allows(context.Request));
        Assert.True(denyPolicy.Allows(context.Request));
    }

    [Theory]
    [InlineData("", "/valid")]
    [InlineData(null, "/valid")]
    [InlineData("POST ", "/valid")]
    [InlineData("PÖST", "/valid")]
    [InlineData("poſt", "/valid")]
    [InlineData("GET\n", "/valid")]
    [InlineData("GET", "/stores//invoices")]
    [InlineData("GET", "/stores/./invoices")]
    [InlineData("GET", "/stores/../invoices")]
    [InlineData("GET", "/stores\\invoices")]
    [InlineData("GET", "/stores/%2Finvoices")]
    [InlineData("GET", "/stores/%5cinvoices")]
    [InlineData("GET", "/stores/%2E%2e/invoices")]
    [InlineData("GET", "/stores/%252finvoices")]
    [InlineData("GET", "/stores/\0/invoices")]
    public void InvalidMethodsAndPathsFailClosed(string method, string path)
    {
        foreach (var text in new[] { "DEFAULT ALLOW", "ALLOW * /**\nDEFAULT DENY" })
        {
            Assert.True(APIKeyPathPolicy.TryParse(text, out var policy, out _));
            Assert.False(policy.Allows(method, path));
            Assert.False(policy.Allows(method, new[] { "/safe", path }));
        }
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
    [InlineData("/api/../api/invoices", "/api/invoices", false)]
    [InlineData("/api/%2finvoices", "/api/invoices", false)]
    [InlineData("/api/%252finvoices", "/api/invoices", false)]
    [InlineData("http://merchant.example/api/../api/invoices", "/api/invoices", false)]
    [InlineData("http://merchant.example/api/%2finvoices", "/api/invoices", false)]
    [InlineData("http://merchant.example/api/%252finvoices", "/api/invoices", false)]
    [InlineData("http://merchant.example/api/invoices?next=/denied", "/api/invoices", true)]
    [InlineData("https://merchant.example/api/invoices", "/api/invoices", true)]
    [InlineData("http://merchant.example?next=/denied", "/", true)]
    public void OriginalRequestTargetsAreValidatedBeforePathMatching(string rawTarget, string path, bool allowed)
    {
        Assert.True(APIKeyPathPolicy.TryParse($"ALLOW GET {path}\nDEFAULT DENY", out var policy, out _));
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = path;
        context.Features.Get<IHttpRequestFeature>().RawTarget = rawTarget;
        Assert.Equal(allowed, policy.Allows(context.Request));
        Assert.Equal(allowed, policy.Allows(context.Request, [path]));
    }
}
