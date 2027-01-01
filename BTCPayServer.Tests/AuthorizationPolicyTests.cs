using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BTCPayServer.Client;
using BTCPayServer.Controllers;
using BTCPayServer.Controllers.Greenfield;
using BTCPayServer.Plugins.Monetization.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NicolasDorier.RateLimits;
using Xunit;

namespace BTCPayServer.Tests;

public class AuthorizationPolicyTests(ITestOutputHelper helper) : UnitTestBase(helper)
{
    private static void AssertPolicy(Type controller, string action, string expectedPolicy)
    {
        var methods = controller.GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .Where(m => m.Name == action)
            .ToArray();
        Assert.NotEmpty(methods);
        foreach (var method in methods)
        {
            var policies = method.GetCustomAttributes<AuthorizeAttribute>(true)
                .Select(a => a.Policy)
                .Where(p => p is not null)
                .ToArray();
            Assert.Contains(expectedPolicy, policies);
        }
    }

    [Fact]
    [Trait("Fast", "Fast")]
    public void InvoiceStatusMutationsRequireManageStatusPermission()
    {
        AssertPolicy(typeof(UIInvoiceController), nameof(UIInvoiceController.ChangeInvoiceState), Policies.CanManageInvoiceStatus);
        AssertPolicy(typeof(GreenfieldInvoiceController), nameof(GreenfieldInvoiceController.MarkInvoiceStatus), Policies.CanManageInvoiceStatus);
    }

    [Fact]
    [Trait("Fast", "Fast")]
    public void ChangeInvoiceStateRequiresAntiforgeryValidation()
    {
        var methods = typeof(UIInvoiceController)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .Where(m => m.Name == nameof(UIInvoiceController.ChangeInvoiceState))
            .ToArray();
        Assert.NotEmpty(methods);
        foreach (var method in methods)
            Assert.Empty(method.GetCustomAttributes<IgnoreAntiforgeryTokenAttribute>(true));
    }

    [Fact]
    [Trait("Fast", "Fast")]
    public void FileUploadRequiresAntiforgeryValidation()
    {
        var method = typeof(UIAppsController).GetMethod(nameof(UIAppsController.FileUpload));
        Assert.NotNull(method);
        Assert.Empty(method.GetCustomAttributes<IgnoreAntiforgeryTokenAttribute>(true));
    }

    [Fact]
    [Trait("Fast", "Fast")]
    public void StoreLookupsAreAwaited()
    {
        // FindStore returns a Task<StoreData?>; passing the Task on (for example as an
        // authorization resource) instead of awaiting it hides the store from its consumer.
        var solution = TestUtils.TryGetSolutionDirectoryInfo();
        var projectDir = Path.Combine(solution.FullName, "BTCPayServer");
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(projectDir, "*.cs", SearchOption.AllDirectories))
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
            foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var name = invocation.Expression switch
                {
                    MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
                    IdentifierNameSyntax identifier => identifier.Identifier.Text,
                    _ => null
                };
                if (name is not "FindStore")
                    continue;
                if (invocation.Parent is AwaitExpressionSyntax)
                    continue;
                var line = invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                offenders.Add($"{Path.GetRelativePath(projectDir, file)}:{line}");
            }
        }
        Assert.Empty(offenders);
    }

    [Fact]
    [Trait("Fast", "Fast")]
    public void AnonymousMonetizationSignupIsRateLimited()
    {
        var method = typeof(UIUserMonetizationController).GetMethod(nameof(UIUserMonetizationController.NewUser));
        Assert.NotNull(method);
        var limit = Assert.Single(method.GetCustomAttributes<RateLimitsFilterAttribute>(true));
        Assert.Equal(ZoneLimits.PublicInvoices, limit.ZoneName);
        Assert.Equal(RateLimitsScope.RemoteAddress, limit.Scope);
    }
}
