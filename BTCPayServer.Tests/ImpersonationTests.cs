using System;
using System.Linq;
using System.Threading.Tasks;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using BTCPayServer.Data;
using BTCPayServer.Plugins.Impersonation;
using BTCPayServer.Services;
using BTCPayServer.Views.Manage;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Session;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace BTCPayServer.Tests;

public class ImpersonationTests(ITestOutputHelper helper) : UnitTestBase(helper)
{
    // The configured public URL need not be the test server's listening address.
    private static async Task<Uri> ReadLoginLink(PlaywrightTester s)
    {
        var qr = await s.Page.Locator(".user-login-code .qr-code").GetAttributeAsync("alt");
        var link = new Uri(qr);
        return new Uri(s.ServerUri, link.PathAndQuery + link.Fragment);
    }

    [Fact]
    [Trait("Fast", "Fast")]
    public void OnlyOneRedemptionSucceeds()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new UserLoginCodeService(cache);
        var user = new ApplicationUser();
        var code = service.Generate(user, user);
        var results = Enumerable.Range(0, 16).AsParallel().Select(_ => service.Redeem(code)).ToArray();
        Assert.Single(results, grant => grant is not null);
    }

    private sealed class Clock : Microsoft.Extensions.Internal.ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;
    }

    [Fact]
    [Trait("Fast", "Fast")]
    public void ConfirmationRequiresTheOriginalBrowserAndDeadline()
    {
        using var services = new ServiceCollection().AddLogging().AddDistributedMemoryCache().AddSession().BuildServiceProvider();
        var sessions = services.GetRequiredService<ISessionStore>();
        var receiver = sessions.Create("receiver", TimeSpan.MaxValue, TimeSpan.MaxValue, () => true, true);
        var other = sessions.Create("other", TimeSpan.MaxValue, TimeSpan.MaxValue, () => true, true);
        var clock = new Clock();
        using var cache = new MemoryCache(new MemoryCacheOptions { Clock = clock });
        var service = new UserLoginCodeService(cache);
        var user = new ApplicationUser();
        var code = service.Generate(user, user);
        var unused = service.Generate(user, user);
        clock.UtcNow += TimeSpan.FromSeconds(50);
        var grant = service.Redeem(code);
        Assert.NotNull(grant);
        var confirmation = service.BeginConfirmation(grant, receiver);
        Assert.Null(service.Redeem(confirmation));
        Assert.Null(service.Confirm(confirmation, other));
        clock.UtcNow += TimeSpan.FromSeconds(11);
        Assert.Null(service.Redeem(unused));
        Assert.Null(service.Confirm(confirmation, receiver));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Playwright", "Playwright")]
    public async Task CanSigninWithLoginCode(bool scan)
    {
        await using var s = CreatePlaywrightTester();
        await s.StartAsync();
        var user = await s.RegisterNewUser(isAdmin: true);
        await s.GoToHome();
        await s.GoToProfile(ManageNavPages.LoginCodes);

        var first = await ReadLoginLink(s);
        await s.Page.ReloadAsync();
        var link = await ReadLoginLink(s);
        Assert.NotEqual(first.Fragment, link.Fragment);
        Assert.Empty(link.Query);
        Assert.StartsWith("#loginCode=", link.Fragment);
        await s.Logout();

        if (scan)
        {
            await s.GoToLogin();
            await s.Page.Locator(".login-form__code").EvaluateAsync("(input, link) => input.value = link", link.AbsoluteUri);
            await s.Page.Locator(".login-form__scan").EvaluateAsync("button => button.click()");
        }
        else
        {
            var url = new UriBuilder(link) { Query = "email=someone@example.com" };
            await s.Page.GotoAsync(url.Uri.AbsoluteUri, new() { WaitUntil = WaitUntilState.Commit });
        }
        await Expect(s.Page.Locator(".login-code-confirmation__email")).ToHaveValueAsync(user);
        Assert.DoesNotContain(link.Fragment, s.Page.Url);
        await s.Page.GetByRole(AriaRole.Button, new() { Name = "Sign in with login code" }).ClickAsync();
        await s.WaitLoggedIn();
        await s.GoToHome();
        await s.GoToProfile();
        await Expect(s.Page.GetByLabel("Email", new() { Exact = true })).ToHaveValueAsync(user);
    }

    [Fact]
    [Trait("Playwright", "Playwright")]
    public async Task CannotConfirmImpersonationAfterTargetBecomesAdmin()
    {
        await using var s = CreatePlaywrightTester();
        await s.StartAsync();
        var admin = s.Server.NewAccount();
        await admin.RegisterAsync(isAdmin: true);
        var target = s.Server.NewAccount();
        await target.RegisterAsync();

        await using var scope = s.Server.PayTester.ServiceProvider.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var codes = scope.ServiceProvider.GetRequiredService<UserLoginCodeService>();
        var code = codes.Generate(await users.FindByIdAsync(admin.UserId), await users.FindByIdAsync(target.UserId));
        await s.Page.GotoAsync(s.Link($"/login/code#loginCode={code}"), new() { WaitUntil = WaitUntilState.Commit });
        await Expect(s.Page.Locator(".login-code-confirmation__email")).ToHaveValueAsync(target.Email);

        var userService = scope.ServiceProvider.GetRequiredService<UserService>();
        Assert.True(await userService.SetAdminUser(target.UserId, true));
        await s.Page.GetByRole(AriaRole.Button, new() { Name = "Sign in with login code" }).ClickAsync();
        await Expect(s.Page.GetByText("Invalid login attempt.")).ToBeVisibleAsync();
    }

    [Fact]
    [Trait("Playwright", "Playwright")]
    public async Task PasswordChangeRevokesIssuedAndPendingLoginCodes()
    {
        await using var s = CreatePlaywrightTester();
        await s.StartAsync();
        var email = await s.RegisterNewUser();
        await s.GoToHome();
        await s.GoToProfile(ManageNavPages.LoginCodes);
        var pending = await ReadLoginLink(s);
        await s.Page.ReloadAsync();
        var issued = await ReadLoginLink(s);
        await using var receiver = await s.Browser.NewContextAsync();
        var page = await receiver.NewPageAsync();
        await page.GotoAsync(pending.AbsoluteUri, new() { WaitUntil = WaitUntilState.Commit });
        await Expect(page.Locator(".login-code-confirmation__email")).ToHaveValueAsync(email);

        var client = new BTCPayServerClient(s.ServerUri, email, s.Password);
        await client.UpdateCurrentUser(new UpdateApplicationUserRequest
        {
            CurrentPassword = s.Password,
            NewPassword = "new-password"
        });
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in with login code" }).ClickAsync();
        await Expect(page.GetByText("Invalid login attempt.")).ToBeVisibleAsync();
        await page.GotoAsync(issued.AbsoluteUri, new() { WaitUntil = WaitUntilState.Commit });
        await Expect(page.GetByText("Invalid login attempt.")).ToBeVisibleAsync();
    }
}
