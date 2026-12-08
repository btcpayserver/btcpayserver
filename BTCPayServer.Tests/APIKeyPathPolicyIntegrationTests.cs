using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using Xunit;

namespace BTCPayServer.Tests;

[Collection(nameof(NonParallelizableCollectionDefinition))]
public class APIKeyPathPolicyIntegrationTests(ITestOutputHelper helper) : UnitTestBase(helper)
{
    [Fact]
    [Trait("Integration", "Integration")]
    public async Task PolicyIsPersistedAndEnforcedWithoutGrantingPermissions()
    {
        using var tester = CreateServerTester();
        await tester.StartAsync();
        var user = tester.NewAccount();
        await user.GrantAccessAsync();
        var accountClient = await user.CreateClient();
        const string policy = "ALLOW GET /api/v1/api-keys/current\nALLOW GET /api/v1/users/me\nDEFAULT DENY";
        var key = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.CanViewProfile)],
            PathPolicy = policy
        });
        Assert.Equal(policy, key.PathPolicy);
        var client = user.CreateClientFromAPIKey(key.ApiKey);
        Assert.Equal(policy, (await client.GetCurrentAPIKeyInfo()).PathPolicy);
        Assert.Equal(user.UserId, (await client.GetCurrentUser()).Id);
        await AssertEx.AssertApiError("unauthenticated", () => client.RevokeCurrentAPIKeyInfo());
        await AssertEx.AssertApiError("unauthenticated", () => client.GetStores());

        // A path Allow does not grant ordinary permissions.
        var noPermissions = await accountClient.CreateAPIKey(new CreateApiKeyRequest { PathPolicy = "DEFAULT ALLOW" });
        await AssertEx.AssertPermissionError(Policies.CanViewProfile, () => user.CreateClientFromAPIKey(noPermissions.ApiKey).GetCurrentUser());

        // Both creation routes reject invalid policies.
        await user.MakeAdmin();
        var invalid = new CreateApiKeyRequest { PathPolicy = "ALLOW GET /api/v1/**" };
        await AssertEx.AssertValidationError(["PathPolicy"], () => accountClient.CreateAPIKey(invalid));
        await AssertEx.AssertValidationError(["PathPolicy"], () => accountClient.CreateAPIKey(user.UserId, invalid));
    }

    [Fact]
    [Trait("Integration", "Integration")]
    public async Task CraftedRequestsCannotBypassPathPolicies()
    {
        using var tester = CreateServerTester();
        await tester.StartAsync();
        var user = tester.NewAccount();
        await user.GrantAccessAsync();
        await user.MakeAdmin();
        var accountClient = await user.CreateClient();
        var methodRestrictedKey = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.Unrestricted)],
            PathPolicy = "DENY GET /api/test/apikey/me/id\nDEFAULT ALLOW"
        });

        foreach (var method in new[] { "GET", "get", "gEt" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized,
                await SendRawRequest(tester, methodRestrictedKey.ApiKey, method, "/api/test/apikey/me/id"));
        }

        var unrestrictedPathKey = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.Unrestricted)],
            PathPolicy = "DEFAULT ALLOW"
        });
        Assert.Equal(HttpStatusCode.OK, await SendRawGet(tester, unrestrictedPathKey.ApiKey, "/api/test/apikey/me/is-admin"));
        var authority = tester.PayTester.ServerUri.Authority;
        Assert.Equal(HttpStatusCode.OK, await SendRawGet(tester, unrestrictedPathKey.ApiKey, $"http://{authority}/api/test/apikey/me/is-admin"));

        var ambiguousTargets = new[]
        {
            "/api/test/apikey/me/./is-admin",
            "/api/test/apikey/me/x/../is-admin",
            "/api/test/apikey/me/%2e/is-admin",
            "/api/test/apikey/me/x/%2E%2e/is-admin",
            "/api/test/apikey/me%2fis-admin",
            "/api/test/apikey/me%252fis-admin",
            "/api/test/apikey/me//is-admin",
            "/api/test/apikey/me%5cis-admin",
            $"http://{authority}/api/test/apikey/me/./is-admin"
        };
        foreach (var target in ambiguousTargets)
        {
            var status = await SendRawGet(tester, unrestrictedPathKey.ApiKey, target);
            Assert.True(status != HttpStatusCode.OK, $"Request target reached a protected endpoint: {target}");
        }
    }

    private static Task<HttpStatusCode> SendRawGet(ServerTester tester, string apiKey, string rawTarget)
        => SendRawRequest(tester, apiKey, "GET", rawTarget);

    private static async Task<HttpStatusCode> SendRawRequest(ServerTester tester, string apiKey, string method, string rawTarget)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, tester.PayTester.Port);
        await using var stream = client.GetStream();
        var request = $"{method} {rawTarget} HTTP/1.1\r\nHost: {tester.PayTester.ServerUri.Authority}\r\nAuthorization: token {apiKey}\r\nConnection: close\r\n\r\n";
        var bytes = Encoding.ASCII.GetBytes(request);
        await stream.WriteAsync(bytes);
        using var reader = new StreamReader(stream, Encoding.ASCII);
        var statusLine = await reader.ReadLineAsync();
        Assert.NotNull(statusLine);
        return (HttpStatusCode)int.Parse(statusLine.Split(' ')[1]);
    }

    [Fact]
    [Trait("Integration", "Integration")]
    public async Task PolicyRestrictsKeyAuthenticationButAllowsAnonymousRoutes()
    {
        using var tester = CreateServerTester();
        await tester.StartAsync();
        var user = tester.NewAccount();
        await user.GrantAccessAsync();
        await user.MakeAdmin();
        var accountClient = await user.CreateClient();
        var key = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.Unrestricted)],
            PathPolicy = "DENY * /api/v1/api-keys/current\nDENY * /api/v1/server/plugins/**\nDEFAULT ALLOW"
        });
        var client = user.CreateClientFromAPIKey(key.ApiKey);
        // Case, trailing slash, and query strings cannot evade a deny.
        await AssertEx.AssertApiError("unauthenticated",
            () => client.SendHttpRequest<object>($"API/v1/API-KEYS/CURRENT/?ignored=true"));
        await AssertEx.AssertApiError("unauthenticated", () => client.GetPlugins());

        var denied = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.Unrestricted)],
            PathPolicy = "DEFAULT DENY"
        });
        var deniedClient = user.CreateClientFromAPIKey(denied.ApiKey);
        await AssertEx.AssertApiError(401, "unauthenticated", () => deniedClient.GetCurrentAPIKeyInfo());
        await AssertEx.AssertApiError(401, "unauthenticated", () => deniedClient.SendHttpRequest<object>($"api/test/apikey/me/id"));
        await AssertEx.AssertApiError(401, "unauthenticated", () => deniedClient.SendHttpRequest<object>($"api/test/apikey/mixed-auth"));

        // Public routes remain accessible even when the presented key denies every path.
        foreach (var path in new[] { "/favicon.ico", "/api/test/apikey/anonymous" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(client.Host, path));
            request.Headers.Authorization = new AuthenticationHeaderValue("token", denied.ApiKey);
            using var response = await tester.PayTester.HttpClient.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // Plugin-style routes outside /api/v1 still work when allowed.
        using var allowedRequest = new HttpRequestMessage(HttpMethod.Get, new Uri(client.Host, "api/test/apikey/me/id"));
        allowedRequest.Headers.Authorization = new AuthenticationHeaderValue("token", key.ApiKey);
        using var allowedResponse = await tester.PayTester.HttpClient.SendAsync(allowedRequest);
        allowedResponse.EnsureSuccessStatusCode();
        Assert.Equal(user.UserId, await allowedResponse.Content.ReadAsStringAsync());
    }
}
