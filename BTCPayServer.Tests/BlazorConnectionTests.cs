using System;
using System.Threading.Tasks;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using Microsoft.Playwright;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace BTCPayServer.Tests;

public class BlazorConnectionTests(ITestOutputHelper helper) : UnitTestBase(helper)
{
    [Theory(Timeout = TestUtils.TestTimeout)]
    [InlineData("disable")]
    [InlineData("password-change")]
    [InlineData("password-reset")]
    [Trait("Playwright", "Playwright")]
    public async Task RevokingSessionsDisconnectsEveryTab(string action)
    {
        await using var tester = CreatePlaywrightTester();
        await tester.StartAsync();
        var email = await tester.RegisterNewUser(isAdmin: true);
        await tester.GoToHome();

        var admin = tester.Server.NewAccount();
        await admin.RegisterAsync(isAdmin: true);
        await using var adminContext = await tester.Browser.NewContextAsync();
        var adminTab = await adminContext.NewPageAsync();
        await adminTab.GotoAsync(new Uri(tester.ServerUri, "login").ToString());
        await adminTab.GetByLabel("Email address", new() { Exact = true }).FillAsync(admin.RegisterDetails.Email);
        await adminTab.GetByLabel("Password", new() { Exact = true }).FillAsync(admin.RegisterDetails.Password);
        await adminTab.GetByRole(AriaRole.Button, new() { Name = "Sign in with password", Exact = true }).ClickAsync();
        var adminClosed = await OpenLoginCodeTab(adminTab);

        var firstClosed = await OpenLoginCodeTab(tester.Page);
        var secondTab = await tester.Page.Context.NewPageAsync();
        var secondClosed = await OpenLoginCodeTab(secondTab);
        var client = new BTCPayServerClient(tester.ServerUri, email, tester.Password);
        if (action == "password-change")
        {
            await client.UpdateCurrentUser(new UpdateApplicationUserRequest
            {
                CurrentPassword = tester.Password,
                NewPassword = "new-password"
            });
        }
        else if (action == "password-reset")
        {
            var user = await client.GetCurrentUser();
            var resetTab = await adminContext.NewPageAsync();
            await resetTab.GotoAsync(new Uri(tester.ServerUri, $"server/users/{user.Id}/reset-password").ToString());
            await resetTab.GetByLabel("Password", new() { Exact = true }).FillAsync("new-password");
            await resetTab.GetByLabel("Confirm password", new() { Exact = true }).FillAsync("new-password");
            await resetTab.GetByRole(AriaRole.Button, new() { Name = "Reset Password", Exact = true }).ClickAsync();
        }
        else
        {
            var adminClient = await admin.CreateClient();
            Assert.True(await adminClient.LockUser(email, true));
        }

        await Task.WhenAll(firstClosed, secondClosed)
            .WaitAsync(TimeSpan.FromSeconds(10), tester.Server.LifetimeToken);

        // The old cookie cannot reopen the dashboard after revocation.
        await tester.Page.GotoAsync(new Uri(tester.ServerUri, "account").ToString());
        await Expect(tester.Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/login\\?"));
        Assert.False(adminClosed.IsCompleted);

        async Task<Task> OpenLoginCodeTab(IPage page)
        {
            var pageUrl = new Uri(tester.ServerUri, "account/login-codes");
            var hubPath = new Uri(pageUrl, "_blazor").AbsolutePath;
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            page.WebSocket += (_, socket) =>
            {
                if (new Uri(socket.Url).AbsolutePath != hubPath)
                    return;
                // The first binary reply comes after the server has accepted the Blazor connection.
                socket.FrameReceived += (_, frame) =>
                {
                    if (frame.Binary is not null)
                        ready.TrySetResult();
                };
                socket.Close += (_, _) => closed.TrySetResult();
            };
            await page.GotoAsync(pageUrl.ToString());
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(10), tester.Server.LifetimeToken);
            await Expect(page.Locator(".user-login-code .qr-code")).ToBeVisibleAsync();
            return closed.Task;
        }
    }
}
