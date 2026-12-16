using System;
using System.Threading.Tasks;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using BTCPayServer.Views.Manage;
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Playwright", "Playwright")]
    public async Task CanSigninWithLoginCode(bool scan)
    {
        await using var s = CreatePlaywrightTester();
        await s.StartAsync();
        var user = await s.RegisterNewUser();
        await s.GoToHome();
        await s.GoToProfile(ManageNavPages.LoginCodes);

        var first = await ReadLoginLink(s);
        await s.Page.ReloadAsync();
        var link = await ReadLoginLink(s);
        Assert.NotEqual(first.Fragment, link.Fragment);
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
