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
    public async Task PoliciesArePersistedValidatedAndEnforced()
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

        await AssertRawRequestEnforcement(tester, accountClient);
        await AssertAuthenticationBoundaries(tester, user, accountClient);
        await AssertUserKeyRoutes(tester, user, accountClient);
    }

    private static async Task AssertUserKeyRoutes(ServerTester tester, TestAccount user, BTCPayServerClient accountClient)
    {
        var other = tester.NewAccount();
        await other.RegisterAsync();
        var request = new CreateApiKeyRequest { Permissions = [Permission.Create(Policies.CanModifyServerSettings)] };
        FormattableString legacyCreate = $"api/v1/users/{other.UserId}/api-keys";
        foreach (var policy in new[]
                 {
                     "DENY POST /api/v1/api-keys/**\nDEFAULT ALLOW",
                     "ALLOW POST /api/v1/users/**\nDEFAULT DENY",
                     "ALLOW POST /api/v1/api-keys\nDEFAULT DENY"
                 })
        {
            var key = await accountClient.CreateAPIKey(new CreateApiKeyRequest { Permissions = request.Permissions, PathPolicy = policy });
            var restricted = user.CreateClientFromAPIKey(key.ApiKey);
            await AssertEx.AssertApiError(401, "unauthenticated", () => restricted.CreateAPIKey(user.UserId, request));
            await AssertEx.AssertApiError(401, "unauthenticated", () => restricted.CreateAPIKey(other.UserId, request));
            await AssertEx.AssertApiError(401, "unauthenticated", () => restricted.SendHttpRequest(legacyCreate, request, HttpMethod.Post));
        }

        var delegated = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = request.Permissions,
            PathPolicy = $"ALLOW POST /api/v1/api-keys/users/{other.UserId}\nDEFAULT DENY"
        });
        var issuer = user.CreateClientFromAPIKey(delegated.ApiKey);
        var issued = await issuer.CreateAPIKey(other.UserId, request);
        Assert.Null(issued.PathPolicy);
        await AssertEx.AssertApiError(401, "unauthenticated", () => issuer.CreateAPIKey(user.UserId, request));

        await issuer.SendHttpRequest(legacyCreate, request, HttpMethod.Post);
        var restrictedKey = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.Unrestricted)],
            PathPolicy = $"ALLOW DELETE /api/v1/api-keys/users/{other.UserId}/{issued.Id}\nDEFAULT DENY"
        });
        var client = user.CreateClientFromAPIKey(restrictedKey.ApiKey);
        FormattableString legacyRevoke = $"api/v1/users/{other.UserId}/api-keys/{issued.Id}";
        await client.SendHttpRequest(legacyRevoke, queryPayload: null, method: HttpMethod.Delete);

        // Older clients can still use both routes with Basic auth or a key without a path policy.
        foreach (var compatible in new[] { accountClient, await user.CreateClient(Policies.Unrestricted) })
        {
            await compatible.SendHttpRequest(legacyCreate, request, HttpMethod.Post);
            var key = await compatible.CreateAPIKey(other.UserId, request);
            await compatible.SendHttpRequest($"api/v1/users/{other.UserId}/api-keys/{key.Id}", queryPayload: null, method: HttpMethod.Delete);
            await AssertEx.AssertApiError(401, "unauthenticated", () => other.CreateClientFromAPIKey(key.ApiKey).GetCurrentAPIKeyInfo());
        }
    }

    [Fact]
    [Trait("Integration", "Integration")]
    public async Task PathRestrictedKeysEvaluateLegacyRoutesAsCanonicalPaths()
    {
        using var tester = CreateServerTester();
        await tester.StartAsync();
        var user = tester.NewAccount();
        await user.GrantAccessAsync();
        await user.RegisterDerivationSchemeAsync("BTC");
        var accountClient = await user.CreateClient(Policies.Unrestricted);
        await AssertInvoiceAliases(tester, user, accountClient);
        await AssertResourceAliases(tester, user, accountClient);
        await AssertWebhookAndRateAliases(user, accountClient);
    }

    private static async Task AssertInvoiceAliases(ServerTester tester, TestAccount user, BTCPayServerClient accountClient)
    {
        var invoice = await accountClient.CreateInvoice(user.StoreId, new CreateInvoiceRequest { Amount = 0.001m, Currency = "BTC" });
        FormattableString shortPath = $"api/v1/invoices/{invoice.Id}";
        FormattableString storePath = $"api/v1/stores/{user.StoreId}/invoices/{invoice.Id}";
        Assert.Equal(invoice.Id, (await accountClient.SendHttpRequest<InvoiceData>(storePath)).Id);
        var policies = new[]
        {
            ($"DENY * /api/v1/stores/{user.StoreId}/invoices/**\nDEFAULT ALLOW", true),
            ("DENY * /api/v1/invoices/**\nDEFAULT ALLOW", false),
            ($"ALLOW GET /api/v1/stores/{user.StoreId}/invoices/**\nDEFAULT DENY", false),
            ("ALLOW GET /api/v1/invoices/**\nDEFAULT DENY", true),
            ($"ALLOW GET /{storePath}\nDEFAULT ALLOW", true)
        };
        foreach (var (policy, allowed) in policies)
        {
            var key = await accountClient.CreateAPIKey(new CreateApiKeyRequest
            {
                Permissions = [Permission.Create(Policies.CanViewInvoices)],
                PathPolicy = policy
            });
            Assert.Equal(allowed ? HttpStatusCode.OK : HttpStatusCode.Unauthorized,
                await SendRawRequest(tester, key.ApiKey, "gEt", $"/{shortPath}"));
            Assert.Equal(allowed ? HttpStatusCode.OK : HttpStatusCode.Unauthorized,
                await SendRawRequest(tester, key.ApiKey, "gEt", $"/{storePath}"));
        }

        var defaultAllow = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.Unrestricted)],
            PathPolicy = "DEFAULT ALLOW"
        });
        var defaultClient = user.CreateClientFromAPIKey(defaultAllow.ApiKey);
        Assert.Equal(invoice.Id, (await defaultClient.GetInvoice(invoice.Id)).Id);
        Assert.Equal("BTC-CHAIN", (await defaultClient.GetStorePaymentMethod(user.StoreId, "BTC-CHAIN")).PaymentMethodId);
        Assert.Equal("BTC-CHAIN", (await accountClient.GetStorePaymentMethod(user.StoreId, "BTC")).PaymentMethodId);
        await defaultClient.SendHttpRequest($"{storePath}/payment-methods", queryPayload: null);
        foreach (var path in new FormattableString[]
                 {
                     $"{storePath}/refund/BTC",
                     $"{shortPath}/refund/BTC",
                     $"api/v1/stores/{user.StoreId}/payment-methods/BTC_OffChain",
                     $"api/v1/stores/{user.StoreId}/payment-methods/BTC/wallet",
                     $"api/v1/stores/{user.StoreId}/payout-processors/LightningAutomatedPayoutSenderFactory/BTC-LightningNetwork",
                     $"api/v1/stores/{user.StoreId}/payout-processors/OnChainAutomatedPayoutSenderFactory/BTC_OnChain"
                 })
            await AssertEx.AssertApiError(401, "unauthenticated", () => defaultClient.SendHttpRequest<object>(path));
        await AssertEx.AssertApiError(401, "unauthenticated",
            () => defaultClient.SendHttpRequest<object>($"{shortPath}/payment-methods/BTC/activate", method: HttpMethod.Post));

        var noPermission = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.CanViewProfile)],
            PathPolicy = "ALLOW GET /api/v1/invoices/**\nDEFAULT DENY"
        });
        await AssertEx.AssertPermissionError(Policies.CanViewInvoices,
            () => user.CreateClientFromAPIKey(noPermission.ApiKey).GetInvoice(invoice.Id));
    }

    private static async Task AssertResourceAliases(ServerTester tester, TestAccount user, BTCPayServerClient accountClient)
    {
        var createKey = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.CanModifyPaymentRequests)],
            PathPolicy = $"ALLOW POST /api/v1/stores/{user.StoreId}/payment-requests\nDEFAULT DENY"
        });
        var createClient = user.CreateClientFromAPIKey(createKey.ApiKey);
        var paymentRequest = await createClient.CreatePaymentRequest(user.StoreId,
            new PaymentRequestBaseData { Title = "Test", Amount = 0.001m, Currency = "BTC" });
        // Creation and update share an action, but are not aliases of each other.
        await AssertEx.AssertApiError(401, "unauthenticated",
            () => createClient.UpdatePaymentRequest(paymentRequest.Id, paymentRequest));

        var updateKey = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.CanModifyPaymentRequests)],
            PathPolicy = "ALLOW PUT /api/v1/payment-requests/**\nDEFAULT DENY"
        });
        paymentRequest.Title = "Updated";
        var updated = await user.CreateClientFromAPIKey(updateKey.ApiKey).UpdatePaymentRequest(paymentRequest.Id, paymentRequest);
        Assert.Equal(paymentRequest.Title, updated.Title);

        var pullPayment = await accountClient.CreatePullPayment(user.StoreId, new CreatePullPaymentRequest
        {
            Name = "Test", Amount = 0.001m, Currency = "BTC", PayoutMethods = ["BTC"]
        });
        var address = await tester.ExplorerNode.GetNewAddressAsync();
        var payout = await accountClient.CreatePayout(user.StoreId, new CreatePayoutThroughStoreRequest
        {
            Amount = 0.0001m, Destination = address.ToString(), PayoutMethodId = "BTC"
        });
        var denyKey = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.Unrestricted)],
            PathPolicy = "DENY * /api/v1/payment-requests/**\nDENY * /api/v1/pull-payments/**\nDENY * /api/v1/payouts/**\nDEFAULT ALLOW"
        });
        var denyClient = user.CreateClientFromAPIKey(denyKey.ApiKey);
        var operations = new (FormattableString Path, HttpMethod Method)[]
        {
            ($"api/v1/stores/{user.StoreId}/payment-requests/{paymentRequest.Id}", HttpMethod.Get),
            ($"api/v1/stores/{user.StoreId}/payment-requests/{paymentRequest.Id}", HttpMethod.Put),
            ($"api/v1/stores/{user.StoreId}/payment-requests/{paymentRequest.Id}/pay", HttpMethod.Post),
            ($"api/v1/stores/{user.StoreId}/pull-payments/{pullPayment.Id}", HttpMethod.Delete),
            ($"api/v1/stores/{user.StoreId}/payouts/{payout.Id}", HttpMethod.Get),
            ($"api/v1/stores/{user.StoreId}/payouts/{payout.Id}/mark-paid", HttpMethod.Post)
        };
        foreach (var (path, method) in operations)
            await AssertEx.AssertApiError(401, "unauthenticated", () => denyClient.SendHttpRequest<object>(path, method: method));
    }

    private static async Task AssertWebhookAndRateAliases(TestAccount user, BTCPayServerClient accountClient)
    {
        var webhook = await accountClient.CreateWebhook(user.StoreId,
            new CreateStoreWebhookRequest { Url = "https://example.com/webhook", Enabled = false });
        var allowKey = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.Unrestricted)],
            PathPolicy = "DEFAULT ALLOW"
        });
        var allowClient = user.CreateClientFromAPIKey(allowKey.ApiKey);
        // Store collections remain canonical, individual webhooks do not use a store prefix.
        Assert.Contains(await allowClient.GetWebhooks(user.StoreId), item => item.Id == webhook.Id);
        Assert.Equal(webhook.Id, (await allowClient.GetWebhook(webhook.Id)).Id);
        Assert.Empty(await allowClient.GetWebhookDeliveries(webhook.Id));
        Assert.NotNull(await allowClient.GetStoreRateConfiguration(user.StoreId));

        var denyKey = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.Unrestricted)],
            PathPolicy = "DENY * /api/v1/webhooks/**\nDENY * /api/v1/stores/*/rates/configuration/primary\nDEFAULT ALLOW"
        });
        var denyClient = user.CreateClientFromAPIKey(denyKey.ApiKey);
        await AssertEx.AssertApiError(401, "unauthenticated", () => denyClient.GetWebhook(webhook.Id));
        await AssertEx.AssertApiError(401, "unauthenticated", () => denyClient.GetWebhookDeliveries(webhook.Id));
        await AssertEx.AssertApiError(401, "unauthenticated", () => denyClient.GetStoreRateConfiguration(user.StoreId));
        foreach (var path in new FormattableString[]
                 {
                     $"api/v1/stores/{user.StoreId}/webhooks/{webhook.Id}",
                     $"api/v1/stores/{user.StoreId}/webhooks/{webhook.Id}/deliveries",
                     $"api/v1/stores/{user.StoreId}/rates/configuration"
                 })
        {
            await allowClient.SendHttpRequest(path, queryPayload: null);
            await AssertEx.AssertApiError(401, "unauthenticated", () => denyClient.SendHttpRequest(path, queryPayload: null));
        }
    }

    private static async Task AssertRawRequestEnforcement(ServerTester tester, BTCPayServerClient accountClient)
    {
        var methodRestrictedKey = await accountClient.CreateAPIKey(new CreateApiKeyRequest
        {
            Permissions = [Permission.Create(Policies.Unrestricted)],
            PathPolicy = "DENY GET /api/test/apikey/me/id\nDEFAULT ALLOW"
        });

        foreach (var method in new[] { "GET", "get", "gEt" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized,
                await SendRawRequest(tester, methodRestrictedKey.ApiKey, method, "/api/test/apikey/me/id"));
            Assert.Equal(HttpStatusCode.OK,
                await SendRawRequest(tester, methodRestrictedKey.ApiKey, method, "/api/test/apikey/me/is-admin"));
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

    private static async Task AssertAuthenticationBoundaries(ServerTester tester, TestAccount user, BTCPayServerClient accountClient)
    {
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
