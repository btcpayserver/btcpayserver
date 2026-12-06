using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using BTCPayServer.Data;
using BTCPayServer.Plugins.PointOfSale;
using BTCPayServer.Services;
using BTCPayServer.Storage.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NBitcoin;
using NBitpayClient;
using Newtonsoft.Json.Linq;
using Xunit;

namespace BTCPayServer.Tests;

public class DisableUIIntegrationTests(ITestOutputHelper helper) : UnitTestBase(helper)
{
    [Fact(Timeout = TestUtils.TestTimeout)]
    [Trait("Integration", "Integration")]
    public async Task CanBootstrapWithUIAlreadyDisabled()
    {
        using var tester = CreateServerTester(newDb: true);
        tester.PayTester.DisableUI = true;
        tester.PayTester.DisableRegistration = true;
        await tester.StartAsync();
        var anonymous = new BTCPayServerClient(tester.PayTester.ServerUri);
        var admin = await anonymous.CreateUser(new CreateApplicationUserRequest
        {
            Email = "headless@example.com",
            Password = "HeadlessAdmin123!",
            IsAdministrator = true
        });
        Assert.Contains("ServerAdmin", admin.Roles);
        var basic = new BTCPayServerClient(tester.PayTester.ServerUri, admin.Email, "HeadlessAdmin123!");
        var key = await basic.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.Unrestricted)]
        });
        var api = new BTCPayServerClient(tester.PayTester.ServerUri, key.ApiKey);
        var store = await api.CreateStore(new CreateStoreRequest { Name = "API-provisioned store" });
        Assert.Equal("API-provisioned store", store.Name);
    }

    [Fact(Timeout = TestUtils.TestTimeout)]
    [Trait("Integration", "Integration")]
    public async Task DisablesManagementButPreservesPaymentFlows()
    {
        using var tester = CreateServerTester(newDb: true);
        await tester.StartAsync();
        var account = tester.NewAccount();
        await account.GrantAccessAsync(isAdmin: true);
        account.RegisterDerivationScheme("BTC", ScriptPubKeyType.Segwit);
        var api = await account.CreateClient(Policies.Unrestricted);
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = tester.PayTester.ServerUri
        };
        using (var login = await http.GetAsync("login"))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        http.DefaultRequestHeaders.Add("Cookie", await CreateAdminCookie(tester, account));
        using (var permissions = await http.GetAsync("misc/permissions"))
            Assert.Equal(HttpStatusCode.OK, permissions.StatusCode);

        tester.PayTester.DisableUI = true;
        await tester.PayTester.RestartAsync();

        foreach (var path in new[]
                 {
                     "", "home", "login", "register", "login/forgot-password", "register/confirm-email",
                     "server/users", "stores", "wallets", "docs", "errors/500", "cheat/permissions",
                     "api-tokens", "api-access-request", "lnurlauth/login-check", "monetization/new-user"
                 })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Accept.ParseAdd("text/html");
            using var response = await http.SendAsync(request);
            await AssertDisabled(response);
        }
        // No antiforgery token, and a valid administrator cookie must not bypass the gate.
        using (var response = await http.PostAsync("login", new FormUrlEncodedContent([])))
            await AssertDisabled(response);
        using (var response = await http.PostAsync("_blazor/negotiate?negotiateVersion=1", null))
            await AssertDisabled(response);
        foreach (var path in new[] { "misc/permissions", "swagger/v1/swagger.json" })
        {
            using var discovery = await http.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, discovery.StatusCode);
            Assert.Equal("application/json", discovery.Content.Headers.ContentType?.MediaType);
        }
        http.DefaultRequestHeaders.Remove("Cookie");
        using (var response = await http.GetAsync("login"))
            await AssertDisabled(response);

        var invoice = await api.CreateInvoice(account.StoreId, new CreateInvoiceRequest
        {
            Amount = 0.01m,
            Currency = "BTC"
        });
        Assert.Equal(invoice.Id, (await api.GetInvoice(invoice.Id)).Id);
        Assert.Equal(invoice.Id, (await account.BitPay.GetInvoiceAsync(invoice.Id, Facade.Merchant)).Id);
        Assert.NotNull(await api.GetHealth());
        Assert.NotNull(await api.SendHttpRequest<JArray>($"misc/permissions"));
        Assert.NotNull(await api.SendHttpRequest<JObject>($"swagger/v1/swagger.json"));

        using (var checkout = await http.GetAsync($"i/{invoice.Id}"))
        {
            Assert.Equal(HttpStatusCode.OK, checkout.StatusCode);
            Assert.Equal("text/html", checkout.Content.Headers.ContentType?.MediaType);
        }
        using (var status = await http.GetAsync($"i/{invoice.Id}/status"))
        {
            Assert.Equal(HttpStatusCode.OK, status.StatusCode);
            Assert.Equal("application/json", status.Content.Headers.ContentType?.MediaType);
        }
        using (var legacy = await http.GetAsync($"invoice?id={invoice.Id}"))
        {
            Assert.Equal(HttpStatusCode.MovedPermanently, legacy.StatusCode);
            Assert.Contains(invoice.Id, legacy.Headers.Location!.ToString());
        }
        using (var asset = await http.GetAsync("main/site.css"))
            Assert.Equal(HttpStatusCode.OK, asset.StatusCode);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using (var socket = new ClientWebSocket())
        {
            var socketUri = new UriBuilder(new Uri(http.BaseAddress!, $"i/{invoice.Id}/status/ws")) { Scheme = "ws" }.Uri;
            await socket.ConnectAsync(socketUri, cts.Token);
            Assert.Equal(WebSocketState.Open, socket.State);
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", cts.Token);
        }
        foreach (var hub in new[] { "apps/hub", "payment-requests/hub" })
        {
            using var response = await http.PostAsync($"{hub}/negotiate?negotiateVersion=1", null);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.NotNull(JObject.Parse(await response.Content.ReadAsStringAsync())["connectionToken"]);
        }

        using (var boltcard = await http.GetAsync("boltcard"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, boltcard.StatusCode);
            Assert.Contains("Missing p, c, or k1", await boltcard.Content.ReadAsStringAsync());
        }
        using (var lnurl = await http.GetAsync("lnurlp/verify/invalid-hash"))
        {
            Assert.Equal(HttpStatusCode.NotFound, lnurl.StatusCode);
            Assert.Equal("ERROR", JObject.Parse(await lnurl.Content.ReadAsStringAsync())["status"]?.Value<string>());
        }
        using (var payButton = await http.GetAsync("api/v1/invoices"))
        {
            Assert.Equal(HttpStatusCode.OK, payButton.StatusCode);
            Assert.Equal("text/html", payButton.Content.Headers.ContentType?.MediaType);
        }

        var pos = await api.CreatePointOfSaleApp(account.StoreId, new PointOfSaleAppRequest
        {
            AppName = "Headless storefront"
        });
        using (var page = await http.GetAsync($"apps/{pos.Id}/pos"))
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);

        var files = tester.PayTester.GetService<FileService>();
        using (var stream = new MemoryStream("storefront upload"u8.ToArray()))
        {
            var file = await files.AddFile(new FormFile(stream, 0, stream.Length, "file", "storefront.txt"), account.UserId);
            var url = await files.GetFileUrl(http.BaseAddress!, file.Id);
            Assert.Equal("storefront upload", await http.GetStringAsync(url));
        }

        var settings = tester.PayTester.GetService<SettingsRepository>();
        await settings.UpdateSetting(new PoliciesSettings
        {
            RootAppId = pos.Id,
            RootAppType = PointOfSaleAppType.AppType
        });
        using (var root = await http.GetAsync(""))
            Assert.Equal(HttpStatusCode.OK, root.StatusCode);
        await settings.UpdateSetting(new PoliciesSettings
        {
            DomainToAppMapping =
            [
                new() { Domain = "storefront.example", AppId = pos.Id, AppType = PointOfSaleAppType.AppType }
            ]
        });
        using (var request = new HttpRequestMessage(HttpMethod.Get, ""))
        {
            request.Headers.Host = "storefront.example";
            using var root = await http.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, root.StatusCode);
        }
        using (var unmappedRoot = await http.GetAsync(""))
            await AssertDisabled(unmappedRoot);

        foreach (var code in new[] { 403, 404, 429, 500 })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"_tests/storefront/status/{code}");
            request.Headers.Accept.ParseAdd("text/html");
            using var response = await http.SendAsync(request);
            Assert.Equal(code, (int)response.StatusCode);
            Assert.Equal("", await response.Content.ReadAsStringAsync());
        }
        using (var response = await http.GetAsync("_tests/storefront/throw"))
        {
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.Equal("", await response.Content.ReadAsStringAsync());
        }

        tester.PayTester.DisableUI = false;
        await tester.PayTester.RestartAsync();
        using var restoredLogin = await http.GetAsync("login");
        Assert.Equal(HttpStatusCode.OK, restoredLogin.StatusCode);
    }

    private static async Task AssertDisabled(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.Equal("", await response.Content.ReadAsStringAsync());
    }

    private static async Task<string> CreateAdminCookie(ServerTester tester, TestAccount account)
    {
        await using var scope = tester.PayTester.ServiceProvider.CreateAsyncScope();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();
        var principal = await signIn.CreateUserPrincipalAsync((await signIn.UserManager.FindByIdAsync(account.UserId))!);
        var options = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);
        var ticket = new AuthenticationTicket(principal, new AuthenticationProperties(), IdentityConstants.ApplicationScheme);
        return $"{options.Cookie.Name}={options.TicketDataFormat.Protect(ticket)}";
    }
}

[Route("_tests/storefront")]
public class UIHeadlessProbeController : Controller
{
    [HttpGet("status/{code:int}")]
    public IActionResult Status(int code) => StatusCode(code);

    [HttpGet("throw")]
    public IActionResult Throw() => throw new InvalidOperationException("Test exception handling without UI.");
}
