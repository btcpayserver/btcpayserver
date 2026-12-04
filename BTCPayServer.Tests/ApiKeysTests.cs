using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Constants;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using BTCPayServer.Controllers.Greenfield;
using BTCPayServer.Data;
using BTCPayServer.Security.Greenfield;
using BTCPayServer.Views.Manage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace BTCPayServer.Tests
{
    public class ApiKeysTests(ITestOutputHelper helper) : UnitTestBase(helper)
    {
        public const string TestApiPath = "api/test/apikey";

        [Fact]
        [Trait("Playwright", "Playwright-2")]
        public async Task CanCreateApiKeyWithPathPolicy()
        {
            await using var s = CreatePlaywrightTester();
            await s.StartAsync();
            var user = s.Server.NewAccount();
            await user.GrantAccessAsync();
            await s.GoToLogin();
            await s.LogIn(user.RegisterDetails.Email, user.RegisterDetails.Password);
            await s.GoToProfile(ManageNavPages.APIKeys);
            await s.ClickPagePrimary();
            var editor = s.Page.Locator(".api-key-path-policy__editor");
            await Expect(editor).ToBeHiddenAsync();
            var toggle = s.Page.Locator(".api-key-path-policy__toggle");
            await toggle.CheckAsync();
            await Expect(editor).ToBeVisibleAsync();
            await editor.FillAsync("ALLOW GET /api/v1/api-keys/current");
            await s.ClickPagePrimary();
            await Expect(s.Page.Locator(".api-key-path-policy__error")).ToContainTextAsync("DEFAULT");
            await Expect(toggle).ToBeCheckedAsync();
            await Expect(editor).ToBeVisibleAsync();
            const string policy = "ALLOW GET /api/v1/api-keys/current\nDEFAULT DENY";
            await editor.FillAsync(policy);
            await s.ClickPagePrimary();
            var key = await (await s.FindAlertMessage()).Locator("code").TextContentAsync();
            var details = s.Page.Locator(".api-key-list__details").Filter(new() { HasText = policy });
            await Expect(details).ToBeHiddenAsync();
            await s.Page.Locator(".api-key-list__details-toggle").First.ClickAsync();
            await Expect(details).ToBeVisibleAsync();
            await Expect(details.Locator(".api-key-list__path-policy-text")).ToHaveTextAsync(policy);
            await Expect(details.Locator(".api-key-list__permissions")).ToContainTextAsync("No permissions");
            await details.Locator(".api-key-list__reveal").ClickAsync();
            await Expect(details.Locator(".api-key-list__key code").Last).ToHaveTextAsync(key);
            Assert.Equal(policy, (await user.CreateClientFromAPIKey(key).GetCurrentAPIKeyInfo()).PathPolicy.ReplaceLineEndings("\n"));

            // A valid cookie can authenticate independently of the denied API key.
            foreach (var path in new[] { "account/apikeys", $"{TestApiPath}/mixed-auth" })
            {
                var response = await s.Page.Context.APIRequest.GetAsync(new Uri(s.ServerUri, path).ToString(),
                    new() { Headers = new Dictionary<string, string> { ["Authorization"] = $"token {key}" }, MaxRedirects = 0 });
                Assert.Equal(200, response.Status);
            }

            // Turning the toggle off must not save a hidden, previously entered policy.
            await s.ClickPagePrimary();
            await s.Page.Locator(".api-key-path-policy__toggle").CheckAsync();
            await editor.FillAsync("DEFAULT DENY");
            await s.Page.Locator(".api-key-path-policy__toggle").UncheckAsync();
            await Expect(editor).ToBeHiddenAsync();
            await s.ClickPagePrimary();
            var unrestrictedKey = await (await s.FindAlertMessage()).Locator("code").TextContentAsync();
            Assert.Null((await user.CreateClientFromAPIKey(unrestrictedKey).GetCurrentAPIKeyInfo()).PathPolicy);
        }

        [Fact]
        [Trait("Playwright", "Playwright-2")]
        public async Task CanCreateApiKeys()
        {
            //there are 2 ways to create api keys:
            //as a user through your profile
            //as an external application requesting an api key from a user

            await using var s = CreatePlaywrightTester();
            await s.StartAsync();
            var tester = s.Server;

            var user = tester.NewAccount();
            await user.GrantAccessAsync();
            await user.MakeAdmin(false);
            await s.GoToLogin();
            await s.LogIn(user.RegisterDetails.Email, user.RegisterDetails.Password);
            await s.GoToProfile(ManageNavPages.APIKeys);
            await s.ClickPagePrimary();

            async Task AssertNoPermission(string permission)
            {
                await s.Page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
                var txt = await s.Page.ContentAsync();
                Assert.DoesNotContain(permission, txt);
            }

            async Task AssertPermission(string permission)
            {
                await s.Page.Locator($".text-muted:has-text('{permission}')").WaitForAsync();
            }

            //not an admin, so this permission should not show
            await AssertNoPermission("btcpay.server.canmodifyserversettings");
            await user.MakeAdmin();
            await s.Logout();
            await s.GoToLogin();
            await s.LogIn(user.RegisterDetails.Email, user.RegisterDetails.Password);
            await s.GoToProfile(ManageNavPages.APIKeys);
            await s.ClickPagePrimary();
            await AssertPermission("btcpay.server.canmodifyserversettings");

            // A checked checkbox posts "true,false". Verify that another binding error can redisplay the form.
            var storePermission = s.Page.Locator("#btcpay\\.store\\.canmodifystoresettings");
            await storePermission.SetCheckedAsync(true);
            var storePermissionValueName = await storePermission.GetAttributeAsync("name");
            var storeModeName = storePermissionValueName!.Replace(".Value", ".StoreMode");
            var storeMode = s.Page.Locator($"input[name='{storeModeName}']");
            await storeMode.EvaluateAsync("element => element.value = 'invalid'");
            await s.ClickPagePrimary();
            Assert.True(await storePermission.IsCheckedAsync());
            await storeMode.EvaluateAsync("element => element.value = 'AllStores'");

            //server management should show now
            await s.Page.SetCheckedAsync("#btcpay\\.server\\.canmodifyserversettings", true);
            await s.Page.SetCheckedAsync("#btcpay\\.store\\.canmodifystoresettings", true);
            await s.Page.SetCheckedAsync("#btcpay\\.user\\.canviewprofile", true);
            await s.ClickPagePrimary();
            var superApiKey = new APIKeyRepository.Selector.ByApiKey(await (await s.FindAlertMessage()).Locator("code").TextContentAsync());

            //this api key has access to everything
            await TestApiAgainstAccessToken(superApiKey, tester, user, Policies.CanModifyServerSettings, Policies.CanModifyStoreSettings,
                Policies.CanViewProfile);
            await s.ClickPagePrimary();
            await s.Page.SetCheckedAsync("#btcpay\\.server\\.canmodifyserversettings", true);
            await s.ClickPagePrimary();
            var serverOnlyApiKey = new APIKeyRepository.Selector.ByApiKey(await (await s.FindAlertMessage()).Locator("code").TextContentAsync());
            await TestApiAgainstAccessToken(serverOnlyApiKey, tester, user,
                Policies.CanModifyServerSettings);

            await s.ClickPagePrimary();
            await s.Page.SetCheckedAsync("#btcpay\\.store\\.canmodifystoresettings", true);
            await s.ClickPagePrimary();
            var allStoreOnlyApiKey = new APIKeyRepository.Selector.ByApiKey(await (await s.FindAlertMessage()).Locator("code").TextContentAsync());
            await TestApiAgainstAccessToken(allStoreOnlyApiKey, tester, user,
                Policies.CanModifyStoreSettings);

            await s.ClickPagePrimary();
            await s.Page.Locator("button[value='btcpay.store.canmodifystoresettings:change-store-mode']").ClickAsync();
            //there should be a store already by default in the dropdown
            var getPermissionValueIndex =
                await s.Page.Locator("input[value='btcpay.store.canmodifystoresettings']")
                    .GetAttributeAsync("name");
            getPermissionValueIndex = getPermissionValueIndex!.Replace(".Permission", ".SpecificStores[0]");
            await s.Page.SelectOptionAsync($"[name='{getPermissionValueIndex}']", user.StoreId);
            await s.ClickPagePrimary();
            var selectiveStoreApiKey = new APIKeyRepository.Selector.ByApiKey(await (await s.FindAlertMessage()).Locator("code").TextContentAsync());
            await TestApiAgainstAccessToken(selectiveStoreApiKey, tester, user,
                Permission.Create(Policies.CanModifyStoreSettings, user.StoreId).ToString());

            await s.ClickPagePrimary(); // New API key
            await s.ClickPagePrimary(); // Generate
            var noPermissionsApiKey = new APIKeyRepository.Selector.ByApiKey(await (await s.FindAlertMessage()).Locator("code").TextContentAsync());
            await TestApiAgainstAccessToken(noPermissionsApiKey, tester, user);
            await Assert.ThrowsAnyAsync<HttpRequestException>(async () =>
            {
                await TestApiAgainstAccessToken<bool>("incorrect key", $"{TestApiPath}/me/id",
                    tester.PayTester.HttpClient);
            });

            TestLogs.LogInformation("Checking authorize screen");

            //let's test the authorized screen now
            //options for authorize are:
            //applicationName
            //redirect
            //permissions
            //strict
            //selectiveStores
            var applicationName = "testapp";
            var callbackUrl = s.ServerUri + "postredirect-callback-test";
            var authUrl = BTCPayServerClient.GenerateAuthorizeUri(s.ServerUri,
                new[] { Policies.CanModifyServerSettings }, redirect: new Uri(callbackUrl)).ToString() + $"&applicationName={applicationName}";

            // No upfront store selection with only server settings
            await s.GoToUrl(authUrl);
            await s.Page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
            var pageContent = await s.Page.ContentAsync();
            Assert.Contains(applicationName, pageContent);
            Assert.True(await s.Page.Locator("select#StoreId").CountAsync() == 0);

            // No upfront store selection with selectiveStores being false
            authUrl = BTCPayServerClient.GenerateAuthorizeUri(s.ServerUri,
                new[] { Policies.CanModifyStoreSettings, Policies.CanModifyServerSettings }, selectiveStores: false,
                redirect: new Uri(callbackUrl)).ToString();
            await s.GoToUrl(authUrl);
            await s.Page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
            Assert.True(await s.Page.Locator("select#StoreId").CountAsync() == 0);

            // Now with store settings
            authUrl = BTCPayServerClient.GenerateAuthorizeUri(s.ServerUri,
                new[] { Policies.CanModifyStoreSettings, Policies.CanModifyServerSettings }, selectiveStores: true,
                redirect: new Uri(callbackUrl)).ToString();
            await s.GoToUrl(authUrl);

            // Select a store
            await s.Page.SelectOptionAsync("#StoreId", user.StoreId);
            await s.Page.Locator("#continue").ClickAsync();

            Assert.Equal("hidden", (await s.Page.GetAttributeAsync("#btcpay\\.store\\.canmodifystoresettings", "type"))?.ToLowerInvariant());
            Assert.Equal("true", (await s.Page.GetAttributeAsync("#btcpay\\.store\\.canmodifystoresettings", "value"))?.ToLowerInvariant());
            Assert.Equal("hidden", (await s.Page.GetAttributeAsync("#btcpay\\.server\\.canmodifyserversettings", "type"))?.ToLowerInvariant());
            Assert.Equal("true", (await s.Page.GetAttributeAsync("#btcpay\\.server\\.canmodifyserversettings", "value"))?.ToLowerInvariant());
            var pageContent2 = await s.Page.ContentAsync();
            Assert.DoesNotContain("change-store-mode", pageContent2);

            await s.Page.Locator("#consent-yes").ClickAsync();
            await s.Page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
            Assert.Equal(callbackUrl, s.Page.Url);

            var apiKeyRepo = s.Server.PayTester.GetService<APIKeyRepository>();
            var accessToken = await GetAccessTokenFromCallbackResult(s);
            var initialApplicationKey = accessToken;
            await TestApiAgainstAccessToken(accessToken, tester, user,
                (await apiKeyRepo.GetKey(accessToken)).GetBlob().Permissions);

            // An application-provided store scope must not bypass the user's store selection
            authUrl = BTCPayServerClient.GenerateAuthorizeUri(s.ServerUri,
                new[] { $"{Policies.CanModifyStoreSettings}:otherstore" }, selectiveStores: true,
                redirect: new Uri(callbackUrl)).ToString();
            await s.GoToUrl(authUrl);
            await Expect(s.Page.Locator("select#StoreId")).ToHaveCountAsync(1);

            authUrl = BTCPayServerClient.GenerateAuthorizeUri(s.ServerUri,
                new[] { Policies.CanModifyStoreSettings, $"{Policies.CanModifyStoreSettings}:otherstore" }, selectiveStores: true,
                redirect: new Uri(callbackUrl)).ToString();
            await s.GoToUrl(authUrl);
            await s.Page.SelectOptionAsync("#StoreId", user.StoreId);
            await s.Page.Locator("#continue").ClickAsync();
            await s.Page.Locator("#consent-yes").ClickAsync();
            await Expect(s.Page).ToHaveURLAsync(callbackUrl);

            accessToken = await GetAccessTokenFromCallbackResult(s);
            Assert.Equal(new[] { Permission.Create(Policies.CanModifyStoreSettings, user.StoreId).ToString() },
                (await apiKeyRepo.GetKey(accessToken)).GetBlob().Permissions);

            authUrl = BTCPayServerClient.GenerateAuthorizeUri(s.ServerUri,
                new[] { Policies.CanModifyStoreSettings, Policies.CanModifyServerSettings }, false, true, new Uri(callbackUrl)).ToString();

            await s.GoToUrl(authUrl);
            var kukksappPageContent = await s.Page.ContentAsync();
            Assert.DoesNotContain("kukksappname", kukksappPageContent);

            // Select a store
            await s.Page.SelectOptionAsync("#StoreId", user.StoreId);
            await s.Page.Locator("#continue").ClickAsync();

            Assert.Equal("checkbox", (await s.Page.GetAttributeAsync("#btcpay\\.store\\.canmodifystoresettings", "type"))?.ToLowerInvariant());
            Assert.Equal("true", (await s.Page.GetAttributeAsync("#btcpay\\.store\\.canmodifystoresettings", "value"))?.ToLowerInvariant());
            Assert.Equal("checkbox", (await s.Page.GetAttributeAsync("#btcpay\\.server\\.canmodifyserversettings", "type"))?.ToLowerInvariant());
            Assert.Equal("true", (await s.Page.GetAttributeAsync("#btcpay\\.server\\.canmodifyserversettings", "value"))?.ToLowerInvariant());

            await s.Page.SetCheckedAsync("#btcpay\\.server\\.canmodifyserversettings", false);
            await s.Page.Locator("#consent-yes").ClickAsync();
            await s.Page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
            Assert.Equal(callbackUrl, s.Page.Url);

            accessToken = await GetAccessTokenFromCallbackResult(s);
            // The permission the user rejected isn't granted
            Assert.Equal(new[] { Permission.Create(Policies.CanModifyStoreSettings, user.StoreId).ToString() },
                (await apiKeyRepo.GetKey(accessToken)).GetBlob().Permissions);
            await TestApiAgainstAccessToken(accessToken, tester, user,
                (await apiKeyRepo.GetKey(accessToken)).GetBlob().Permissions);

            TestLogs.LogInformation("Checking repeated authorization");
            authUrl = BTCPayServerClient.GenerateAuthorizeUri(s.ServerUri,
                new[] { Policies.CanModifyStoreSettings, Policies.CanModifyServerSettings }, false, true, new Uri(callbackUrl)).ToString();

            // The same application and store still require consent and generate a fresh key.
            await s.GoToUrl(authUrl);

            // Select the same store
            await s.Page.SelectOptionAsync("#StoreId", user.StoreId);
            await s.Page.Locator("#continue").ClickAsync();

            await Expect(s.Page.Locator("#consent-yes")).ToBeVisibleAsync();
            await s.Page.Locator(".api-key-expiration__preset").SelectOptionAsync("7");
            await s.Page.Locator(".api-key-authorization__back button").ClickAsync();
            await s.Page.SelectOptionAsync("#StoreId", user.StoreId);
            await s.Page.Locator("#continue").ClickAsync();
            await Expect(s.Page.Locator(".api-key-expiration__preset")).ToHaveValueAsync("7");
            await s.Page.Locator("#consent-yes").ClickAsync();
            await Expect(s.Page).ToHaveURLAsync(callbackUrl);
            var freshApplicationKey = await GetAccessTokenFromCallbackResult(s);
            Assert.NotEqual(initialApplicationKey.ApiKey, freshApplicationKey.ApiKey);
            Assert.Null((await user.CreateClientFromAPIKey(initialApplicationKey.ApiKey).GetCurrentAPIKeyInfo()).ExpiresAt);
            Assert.NotNull((await user.CreateClientFromAPIKey(freshApplicationKey.ApiKey).GetCurrentAPIKeyInfo()).ExpiresAt);

            // A different callback still requires consent before disclosing a key.
            authUrl = BTCPayServerClient.GenerateAuthorizeUri(s.ServerUri,
                new[] { Policies.CanModifyStoreSettings, Policies.CanModifyServerSettings }, false, true,
                new Uri("https://international.local/callback")).ToString();

            await s.GoToUrl(authUrl);

            // Select the same store
            await s.Page.SelectOptionAsync("#StoreId", user.StoreId);
            await s.Page.Locator("#continue").ClickAsync();

            await Expect(s.Page.Locator("#consent-yes")).ToBeVisibleAsync();
            Assert.False(s.Page.Url.StartsWith("https://international.local/callback"));

            // Make sure we can check all permissions when not an admin
            TestLogs.LogInformation("Make sure we can check all permissions when not an admin");
            await user.MakeAdmin(false);
            await s.GoToHome();
            await s.Logout();
            await s.GoToLogin();
            await s.LogIn(user.RegisterDetails.Email, user.RegisterDetails.Password);
            await s.GoToUrl("/account/apikeys");
            await s.ClickPagePrimary();
            int checkedPermissionCount = await s.Page.Locator(".form-check-input").CountAsync();
            await s.Page.EvaluateAsync("document.querySelectorAll('#Permissions .form-check-input').forEach(i => i.click())");

            TestLogs.LogInformation("Generating API key");
            await s.ClickPagePrimary();
            var allAPIKey = await (await s.FindAlertMessage()).Locator("code").TextContentAsync();

            TestLogs.LogInformation($"Checking API key permissions: {allAPIKey}");
            var apikeydata = await TestApiAgainstAccessToken<ApiKeyData>(allAPIKey, "api/v1/api-keys/current", tester.PayTester.HttpClient);
            Assert.Equal(checkedPermissionCount, apikeydata.Permissions.Length);

            TestLogs.LogInformation("Checking empty permissions");
            authUrl = BTCPayServerClient.GenerateAuthorizeUri(s.ServerUri, Array.Empty<string>(), false, true).ToString();
            await s.GoToUrl(authUrl);
            await s.Page.SelectOptionAsync("#StoreId", user.StoreId);
            await s.Page.Locator("#continue").ClickAsync();
            var emptyPageContent = await s.Page.ContentAsync();
            Assert.Contains("There are no associated permissions to the API key being requested", emptyPageContent);

            await s.Page.Locator(".api-key-expiration__preset").SelectOptionAsync("custom");
            await s.Page.Locator("#consent-yes").ClickAsync();
            await Expect(s.Page.Locator(".api-key-expiration__date")).ToBeFocusedAsync();
            await s.Page.Locator("#consent-no").ClickAsync();
            await Expect(s.Page).ToHaveURLAsync(new Uri(s.ServerUri, "account/apikeys").ToString());
        }

        [Fact]
        [Trait("Playwright", "Playwright-2")]
        public async Task CanRejectSelectiveStoreApiKeyPermission()
        {
            await using var s = CreatePlaywrightTester();
            await s.StartAsync();

            var user = s.Server.NewAccount();
            await user.GrantAccessAsync();
            await user.MakeAdmin(false);
            await s.GoToLogin();
            await s.LogIn(user.RegisterDetails.Email, user.RegisterDetails.Password);

            var callbackUrl = s.ServerUri + "postredirect-callback-test";
            var requestedPermissions = new[] { Policies.CanModifyStoreSettings, Policies.CanViewProfile };
            var authUrl = BTCPayServerClient.GenerateAuthorizeUri(s.ServerUri, requestedPermissions,
                strict: false, selectiveStores: true,
                redirect: new Uri(callbackUrl)).ToString();

            await s.GoToUrl(authUrl);
            await s.Page.SelectOptionAsync("#StoreId", user.StoreId);
            await s.Page.Locator("#continue").ClickAsync();
            await s.Page.SetCheckedAsync("#btcpay\\.store\\.canmodifystoresettings", false);
            await s.Page.Locator("#consent-yes").ClickAsync();
            await s.Page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);

            var apiKeyRepo = s.Server.PayTester.GetService<APIKeyRepository>();
            var accessToken = await GetAccessTokenFromCallbackResult(s);
            var permissions = (await apiKeyRepo.GetKey(accessToken)).GetBlob().Permissions;
            Assert.Equal(new[] { Policies.CanViewProfile }, permissions);

            // Show consent again so the user can decide whether to grant the newly requested permission.
            var previousAccessToken = accessToken;
            await s.GoToUrl(authUrl);
            Assert.Equal(1, await s.Page.Locator("select#StoreId").CountAsync());

            await s.Page.SelectOptionAsync("#StoreId", user.StoreId);
            await s.Page.Locator("#continue").ClickAsync();
            await s.Page.Locator("#consent-yes").ClickAsync();
            await s.Page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);

            accessToken = await GetAccessTokenFromCallbackResult(s);
            Assert.NotEqual(previousAccessToken.ApiKey, accessToken.ApiKey);
            await user.CreateClientFromAPIKey(previousAccessToken.ApiKey).GetCurrentAPIKeyInfo();
            permissions = (await apiKeyRepo.GetKey(accessToken)).GetBlob().Permissions;
            Assert.Contains(Policies.CanViewProfile, permissions);
            Assert.Contains(Permission.Create(Policies.CanModifyStoreSettings, user.StoreId).ToString(), permissions);
        }

        [Fact]
        [Trait("Playwright", "Playwright-2")]
        public async Task CanCreateApiKeysWithExpirationPresets()
        {
            await using var s = CreatePlaywrightTester();
            await s.StartAsync();
            var user = s.Server.NewAccount();
            await user.GrantAccessAsync();
            await s.GoToLogin();
            await s.LogIn(user.RegisterDetails.Email, user.RegisterDetails.Password);
            await s.GoToProfile(ManageNavPages.APIKeys);

            var keyCount = 0;
            foreach (var hours in new[] { 0, 1, 24, 7 * 24 })
            {
                await s.ClickPagePrimary();
                var preset = s.Page.Locator(".api-key-expiration__preset");
                await Expect(preset).ToHaveValueAsync("none");
                await preset.SelectOptionAsync(hours switch { 0 => "none", 1 => "hour", _ => (hours / 24).ToString() });
                var before = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                await s.ClickPagePrimary();
                var apiKey = await (await s.FindAlertMessage()).Locator("code").TextContentAsync();
                var info = await user.CreateClientFromAPIKey(apiKey).GetCurrentAPIKeyInfo();
                if (hours == 0)
                {
                    Assert.Null(info.ExpiresAt);
                }
                else
                {
                    Assert.NotNull(info.ExpiresAt);
                    Assert.InRange(info.ExpiresAt.Value, before.AddHours(hours), DateTimeOffset.UtcNow.AddHours(hours));
                }
                await Expect(s.Page.Locator(".api-key-list__expiration")).ToHaveCountAsync(++keyCount);
                if (hours > 0)
                    await Expect(s.Page.Locator(".api-key-list__expiration time").First).ToContainTextAsync("in ");
            }
        }

        [Fact]
        [Trait("Playwright", "Playwright-2")]
        public async Task CustomApiKeyExpirationSurvivesValidationAndPermissionChanges()
        {
            await using var s = CreatePlaywrightTester();
            await s.StartAsync();
            var cdp = await s.Page.Context.NewCDPSessionAsync(s.Page);
            await cdp.SendAsync("Emulation.setTimezoneOverride", new Dictionary<string, object> { ["timezoneId"] = "America/New_York" });
            var user = s.Server.NewAccount();
            await user.GrantAccessAsync();
            await s.GoToLogin();
            await s.LogIn(user.RegisterDetails.Email, user.RegisterDetails.Password);
            await s.GoToProfile(ManageNavPages.APIKeys);
            await s.ClickPagePrimary();

            var preset = s.Page.Locator(".api-key-expiration__preset");
            var date = s.Page.Locator(".api-key-expiration__date");
            await preset.SelectOptionAsync("custom");
            await s.Page.Locator("#btcpay\\.user\\.canviewprofile").SetCheckedAsync(true);
            foreach (var invalidDate in new[] { "", "2000-01-01" })
            {
                await date.FillAsync(invalidDate);
                // Exercise server validation rather than the browser's required/date range validation.
                await s.Page.Locator("#page-primary").EvaluateAsync("element => element.formNoValidate = true");
                await s.ClickPagePrimary();
                await Expect(s.Page.Locator(".validation-summary-errors")).ToBeVisibleAsync();
                await Expect(preset).ToHaveValueAsync("custom");
                await Expect(date).ToHaveValueAsync(invalidDate);
                await Expect(s.Page.Locator("#btcpay\\.user\\.canviewprofile")).ToBeCheckedAsync();
            }

            // The second Sunday in March loses an hour in New York. Expire at the following
            // local midnight (04:00 UTC), not 24 hours after the selected day's midnight.
            var selectedDate = new DateOnly(DateTimeOffset.UtcNow.Year + 1, 3, 8);
            selectedDate = selectedDate.AddDays((7 - (int)selectedDate.DayOfWeek) % 7);
            var selectedDay = selectedDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var expectedExpiration = new DateTimeOffset(selectedDate.Year, 3, selectedDate.Day + 1, 4, 0, 0, TimeSpan.Zero);
            await date.FillAsync(selectedDay);
            await s.Page.Locator("button[value='btcpay.store.canmodifystoresettings:change-store-mode']").ClickAsync();
            await Expect(preset).ToHaveValueAsync("custom");
            await Expect(date).ToHaveValueAsync(selectedDay);
            await s.ClickPagePrimary();
            var apiKey = await (await s.FindAlertMessage()).Locator("code").TextContentAsync();
            var client = user.CreateClientFromAPIKey(apiKey);
            var info = await client.GetCurrentAPIKeyInfo();
            Assert.Equal(expectedExpiration, info.ExpiresAt);
            Assert.Contains(Permission.Create(Policies.CanViewProfile), info.Permissions);
            await Expect(s.Page.Locator(".api-key-list__expiration")).ToHaveCountAsync(1);

            await using (var context = s.Server.PayTester.GetService<ApplicationDbContextFactory>().CreateContext())
            {
                var persisted = await context.ApiKeys.SingleAsync(k => k.Id == info.Id);
                persisted.ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1);
                await context.SaveChangesAsync();
            }
            await s.Page.ReloadAsync();
            await Expect(s.Page.Locator(".api-key-list__expired")).ToHaveCountAsync(1);
            await s.Page.Locator(".api-key-list__view-usage").ClickAsync();
            await Expect(s.Page.Locator(".api-key-analysis__all-permissions")).ToContainTextAsync(Policies.CanViewProfile);
            await s.GoToProfile(ManageNavPages.APIKeys);
            await s.Page.GetByRole(AriaRole.Link, new() { Name = "Delete", Exact = true }).ClickAsync();
            await s.Page.Locator("#ConfirmInput").FillAsync("Delete");
            await s.ConfirmModal();
            await Expect(s.Page.Locator(".api-key-list__expiration")).ToHaveCountAsync(0);
            var repository = s.Server.PayTester.GetService<APIKeyRepository>();
            Assert.Null(await repository.GetKey(new APIKeyRepository.Selector.ById(info.Id)));
        }

        [Fact]
        [Trait("Playwright", "Playwright-2")]
        public async Task CannotSubmitCommandForMissingApiKeyPermission()
        {
            await using var s = CreatePlaywrightTester();
            await s.StartAsync();

            var user = s.Server.NewAccount();
            await user.GrantAccessAsync();
            await s.GoToLogin();
            await s.LogIn(user.RegisterDetails.Email, user.RegisterDetails.Password);
            await s.GoToProfile(ManageNavPages.APIKeys);
            await s.ClickPagePrimary();

            const string permission = Policies.CanModifyStoreSettings;
            await s.Page.Locator($"input[value='{permission}']").EvaluateAsync("element => element.remove()");
            var response = await s.Page.RunAndWaitForResponseAsync(
                () => s.Page.Locator($"button[value='{permission}:change-store-mode']").ClickAsync(),
                response => response.Request.Method == "POST");

            Assert.Equal(StatusCodes.Status400BadRequest, response.Status);
        }


        [Fact]
        [Trait("Playwright", "Playwright-2")]
        public async Task CanViewApiKeyPermissionAnalysis()
        {
            await using var s = CreatePlaywrightTester();
            await s.StartAsync();
            var tester = s.Server;
            var user = tester.NewAccount();
            await user.GrantAccessAsync();
            await s.GoToLogin();
            await s.LogIn(user.RegisterDetails.Email, user.RegisterDetails.Password);

            await s.GoToProfile(ManageNavPages.APIKeys);
            await s.ClickPagePrimary();
            await s.Page.SetCheckedAsync("#btcpay\\.store\\.cancreateinvoice", true);
            await s.Page.SetCheckedAsync("#btcpay\\.store\\.canviewinvoices", true);
            await s.ClickPagePrimary();
            var apiKey = await (await s.FindAlertMessage()).Locator("code").TextContentAsync();

            await s.Page.Locator(".api-key-list__view-usage").ClickAsync();

            await Expect(s.Page.Locator(".api-key-analysis__total-count")).ToHaveTextAsync("2");
            await Expect(s.Page.Locator(".api-key-analysis__used-count")).ToHaveTextAsync("0");
            await Expect(s.Page.Locator(".api-key-analysis__unused-count")).ToHaveTextAsync("2");

            var allRows = s.Page.Locator(".api-key-analysis__all-permissions tbody tr");
            await Expect(allRows).ToHaveCountAsync(2);
            await Expect(allRows.Locator(".badge")).ToHaveTextAsync(new[] { "Never Used", "Never Used" });

            await s.Page.GetByRole(AriaRole.Tab, new() { Name = "Used (0)", Exact = true }).ClickAsync();
            var usedRows = s.Page.Locator(".api-key-analysis__used-permissions tbody tr");
            await Expect(usedRows).ToHaveCountAsync(0);

            await s.Page.GetByRole(AriaRole.Tab, new() { Name = "Unused (2)", Exact = true }).ClickAsync();
            var unusedRows = s.Page.Locator(".api-key-analysis__unused-permissions tbody tr");
            await Expect(unusedRows).ToHaveCountAsync(2);

            var firstStoreId = user.StoreId;
            await user.CreateStoreAsync();
            var secondStoreId = user.StoreId;
            var client = user.CreateClientFromAPIKey(apiKey);
            await client.GetInvoices(firstStoreId);
            await client.GetInvoices(secondStoreId);

            var apiKeyRepo = tester.PayTester.GetService<APIKeyRepository>();
            var selector = new APIKeyRepository.Selector.ByApiKey(apiKey);
            // Usage is recorded asynchronously by the permission handler.
            await TestUtils.EventuallyAsync(async () =>
                Assert.Equal(2, (await apiKeyRepo.GetAPIPermissionUsageRecords(selector)).Sum(u => u.UsageCount)));

            await s.Page.ReloadAsync();
            await Expect(s.Page.Locator(".api-key-analysis__total-count")).ToHaveTextAsync("2");
            await Expect(s.Page.Locator(".api-key-analysis__used-count")).ToHaveTextAsync("1");
            await Expect(s.Page.Locator(".api-key-analysis__unused-count")).ToHaveTextAsync("1");
            await s.Page.GetByRole(AriaRole.Tab, new() { Name = "Used (1)", Exact = true }).ClickAsync();
            await Expect(usedRows).ToHaveCountAsync(1);
            await Expect(usedRows.Locator("td").Nth(0)).ToHaveTextAsync(Policies.CanViewInvoices);
            await Expect(usedRows.Locator("td").Nth(1)).ToHaveTextAsync("2");
            await Expect(usedRows.Locator(".badge")).ToHaveTextAsync("Active");

            await s.Page.GetByRole(AriaRole.Tab, new() { Name = "Unused (1)", Exact = true }).ClickAsync();
            await Expect(unusedRows).ToHaveCountAsync(1);
            await Expect(unusedRows.Locator("code")).ToHaveTextAsync(Policies.CanCreateInvoice);

            // Older versions stored only the policy in the Permission column, duplicating it across stores.
            var dbFactory = tester.PayTester.GetService<ApplicationDbContextFactory>();
            await using (var context = dbFactory.CreateContext())
            {
                await context.ApiKeyPermissionUsages.Where(u => u.ApiKeyId == selector.GetId())
                    .ExecuteUpdateAsync(update => update.SetProperty(u => u.Permission, Policies.CanViewInvoices));
            }
            await s.Page.ReloadAsync();
            await s.Page.GetByRole(AriaRole.Tab, new() { Name = "Used (1)", Exact = true }).ClickAsync();
            await Expect(usedRows.Locator("td").Nth(1)).ToHaveTextAsync("2");

            // Reusing a legacy row updates its format without losing its previous count.
            await client.GetInvoices(firstStoreId);
            await TestUtils.EventuallyAsync(async () =>
            {
                var usages = await apiKeyRepo.GetAPIPermissionUsageRecords(selector);
                Assert.Equal(3, usages.Sum(u => u.UsageCount));
                Assert.Contains(usages, u => u.Permission == Permission.Create(Policies.CanViewInvoices, firstStoreId).ToString());
            });
            await s.Page.ReloadAsync();
            await s.Page.GetByRole(AriaRole.Tab, new() { Name = "Used (1)", Exact = true }).ClickAsync();
            await Expect(usedRows.Locator("td").Nth(1)).ToHaveTextAsync("3");

            // Store-specific grants must show only their own usage, not the other store's count.
            var firstGrant = Permission.Create(Policies.CanViewInvoices, firstStoreId).ToString();
            var secondGrant = Permission.Create(Policies.CanViewInvoices, secondStoreId).ToString();
            var scopedClient = await user.CreateClient(firstGrant, secondGrant, Policies.CanCreateInvoice);
            await scopedClient.GetInvoices(firstStoreId);
            await scopedClient.GetInvoices(firstStoreId);
            await scopedClient.GetInvoices(secondStoreId);
            var scopedSelector = new APIKeyRepository.Selector.ByApiKey(scopedClient.APIKey);
            await TestUtils.EventuallyAsync(async () =>
                Assert.Equal(3, (await apiKeyRepo.GetAPIPermissionUsageRecords(scopedSelector)).Sum(u => u.UsageCount)));

            await s.GoToUrl($"api-keys/{scopedSelector.GetId()}/view-analysis", true);
            await Expect(s.Page.Locator(".api-key-analysis__total-count")).ToHaveTextAsync("3");
            await Expect(s.Page.Locator(".api-key-analysis__used-count")).ToHaveTextAsync("2");
            await Expect(s.Page.Locator(".api-key-analysis__unused-count")).ToHaveTextAsync("1");
            await s.Page.GetByRole(AriaRole.Tab, new() { Name = "Used (2)", Exact = true }).ClickAsync();
            await Expect(usedRows).ToHaveCountAsync(2);
            await Expect(usedRows.Filter(new() { HasText = firstGrant }).Locator("td").Nth(1)).ToHaveTextAsync("2");
            await Expect(usedRows.Filter(new() { HasText = secondGrant }).Locator("td").Nth(1)).ToHaveTextAsync("1");

            await using (var context = dbFactory.CreateContext())
            {
                await context.ApiKeyPermissionUsages.Where(u => u.ApiKeyId == scopedSelector.GetId())
                    .ExecuteUpdateAsync(update => update.SetProperty(u => u.Permission, Policies.CanViewInvoices));
            }
            await s.Page.ReloadAsync();
            await s.Page.GetByRole(AriaRole.Tab, new() { Name = "Used (2)", Exact = true }).ClickAsync();
            await Expect(usedRows.Filter(new() { HasText = firstGrant }).Locator("td").Nth(1)).ToHaveTextAsync("2");
            await Expect(usedRows.Filter(new() { HasText = secondGrant }).Locator("td").Nth(1)).ToHaveTextAsync("1");
        }

        [Fact]
        [Trait("Playwright", "Playwright-2")]
        public async Task CannotViewOtherUsersApiKeyAnalysis()
        {
            await using var s = CreatePlaywrightTester();
            await s.StartAsync();
            var tester = s.Server;

            var user1 = tester.NewAccount();
            await user1.GrantAccessAsync();
            var user2 = tester.NewAccount();
            await user2.GrantAccessAsync();

            await s.GoToLogin();
            await s.LogIn(user1.RegisterDetails.Email, user1.RegisterDetails.Password);
            await s.GoToProfile(ManageNavPages.APIKeys);
            await s.ClickPagePrimary();
            await s.ClickPagePrimary();
            var user1ApiKeyId =　new APIKeyRepository.Selector.ByApiKey( await (await s.FindAlertMessage()).Locator("code").TextContentAsync()).GetId();
            await s.Logout();

            await s.GoToLogin();
            await s.LogIn(user2.RegisterDetails.Email, user2.RegisterDetails.Password);
            await s.GoToUrl($"api-keys/{user1ApiKeyId}/view-analysis", true);
            await s.Page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
            Assert.Contains("404", await s.Page.ContentAsync());
        }

        async Task TestApiAgainstAccessToken(APIKeyRepository.Selector.ByApiKey selector, ServerTester tester, TestAccount testAccount,
            params string[] expectedPermissionsArr)
        {
            var accessToken = selector.ApiKey;
            var expectedPermissions = Permission.ToPermissions(expectedPermissionsArr).ToArray();
            var apikeydata = await TestApiAgainstAccessToken<ApiKeyData>(accessToken, $"api/v1/api-keys/current", tester.PayTester.HttpClient);
            var permissions = apikeydata.Permissions;
            TestLogs.LogInformation($"TestApiAgainstAccessToken: Permissions {permissions.Length}");
            Assert.Equal(expectedPermissions.Length, permissions.Length);
            foreach (var expectPermission in expectedPermissions)
            {
                Assert.True(permissions.Any(p => p == expectPermission), $"Missing expected permission {expectPermission}");
            }

            TestLogs.LogInformation("Testing CanViewProfile");
            if (permissions.Contains(Permission.Create(Policies.CanViewProfile)))
            {
                var resultUser = await TestApiAgainstAccessToken<string>(accessToken, $"{TestApiPath}/me/id", tester.PayTester.HttpClient);
                Assert.Equal(testAccount.UserId, resultUser);
            }
            else
            {
                await Assert.ThrowsAnyAsync<HttpRequestException>(async () =>
                {
                    await TestApiAgainstAccessToken<string>(accessToken, $"{TestApiPath}/me/id", tester.PayTester.HttpClient);
                });
            }

            //create a second user to see if any of its data gets messed up in our results.
            TestLogs.LogInformation("Testing second user");
            var secondUser = tester.NewAccount();
            await secondUser.GrantAccessAsync();

            var canModifyAllStores = Permission.Create(Policies.CanModifyStoreSettings);
            var canModifyServer = Permission.Create(Policies.CanModifyServerSettings);
            var unrestricted = Permission.Create(Policies.Unrestricted);
            var selectiveStorePermissions = permissions.Where(p => p.Scope != null && p.Policy == Policies.CanModifyStoreSettings);

            TestLogs.LogInformation("Testing can edit store for first user");
            IEnumerable<Permission> storePermissions = selectiveStorePermissions as Permission[] ?? selectiveStorePermissions.ToArray();

            if (permissions.Contains(canModifyAllStores) || storePermissions.Any())
            {
                var resultStores =
                    await TestApiAgainstAccessToken<Client.Models.StoreData[]>(accessToken, $"{TestApiPath}/me/stores",
                        tester.PayTester.HttpClient);

                foreach (var selectiveStorePermission in storePermissions)
                {
                    Assert.True(await TestApiAgainstAccessToken<bool>(accessToken,
                        $"{TestApiPath}/me/stores/{selectiveStorePermission.Scope}/can-edit",
                        tester.PayTester.HttpClient));

                    Assert.Contains(resultStores,
                        data => data.Id.Equals(selectiveStorePermission.Scope, StringComparison.InvariantCultureIgnoreCase));
                }

                bool shouldBeAuthorized = false;
                if (permissions.Contains(canModifyAllStores) ||
                    storePermissions.Contains(Permission.Create(Policies.CanViewStoreSettings, testAccount.StoreId)))
                {
                    Assert.True(await TestApiAgainstAccessToken<bool>(accessToken,
                        $"{TestApiPath}/me/stores/{testAccount.StoreId}/can-view",
                        tester.PayTester.HttpClient));
                    Assert.Contains(resultStores,
                        data => data.Id.Equals(testAccount.StoreId, StringComparison.InvariantCultureIgnoreCase));
                    shouldBeAuthorized = true;
                }

                if (permissions.Contains(canModifyAllStores) ||
                    storePermissions.Contains(Permission.Create(Policies.CanModifyStoreSettings, testAccount.StoreId)))
                {
                    Assert.True(await TestApiAgainstAccessToken<bool>(accessToken,
                        $"{TestApiPath}/me/stores/{testAccount.StoreId}/can-view",
                        tester.PayTester.HttpClient));
                    Assert.True(await TestApiAgainstAccessToken<bool>(accessToken,
                        $"{TestApiPath}/me/stores/{testAccount.StoreId}/can-edit",
                        tester.PayTester.HttpClient));
                    Assert.Contains(resultStores,
                        data => data.Id.Equals(testAccount.StoreId, StringComparison.InvariantCultureIgnoreCase));
                    shouldBeAuthorized = true;
                }

                if (!shouldBeAuthorized)
                {
                    await Assert.ThrowsAnyAsync<HttpRequestException>(async () =>
                    {
                        await TestApiAgainstAccessToken<bool>(accessToken,
                            $"{TestApiPath}/me/stores/{testAccount.StoreId}/can-edit",
                            tester.PayTester.HttpClient);
                    });
                    await Assert.ThrowsAnyAsync<HttpRequestException>(async () =>
                    {
                        await TestApiAgainstAccessToken<bool>(accessToken,
                            $"{TestApiPath}/me/stores/{testAccount.StoreId}/can-view",
                            tester.PayTester.HttpClient);
                    });
                    Assert.DoesNotContain(resultStores,
                        data => data.Id.Equals(testAccount.StoreId, StringComparison.InvariantCultureIgnoreCase));
                }
            }
            else if (!permissions.Contains(unrestricted))
            {
                await Assert.ThrowsAnyAsync<HttpRequestException>(async () =>
                {
                    await TestApiAgainstAccessToken<bool>(accessToken,
                        $"{TestApiPath}/me/stores/{testAccount.StoreId}/can-edit",
                        tester.PayTester.HttpClient);
                });
            }
            else
            {
                await TestApiAgainstAccessToken<bool>(accessToken,
                    $"{TestApiPath}/me/stores/{testAccount.StoreId}/can-edit",
                    tester.PayTester.HttpClient);
            }

            TestLogs.LogInformation("Testing can edit store for second user");
            if (!permissions.Contains(unrestricted))
            {
                await Assert.ThrowsAnyAsync<HttpRequestException>(async () =>
                {
                    await TestApiAgainstAccessToken<bool>(accessToken, $"{TestApiPath}/me/stores/{secondUser.StoreId}/can-edit",
                        tester.PayTester.HttpClient);
                });
            }
            else
            {
                await TestApiAgainstAccessToken<bool>(accessToken, $"{TestApiPath}/me/stores/{secondUser.StoreId}/can-edit",
                    tester.PayTester.HttpClient);
            }

            TestLogs.LogInformation("Testing can edit store for second user expectation met");

            TestLogs.LogInformation($"Testing CanModifyServer with {permissions.Contains(canModifyServer)}");
            if (permissions.Contains(canModifyServer))
            {
                Assert.True(await TestApiAgainstAccessToken<bool>(accessToken,
                    $"{TestApiPath}/me/is-admin",
                    tester.PayTester.HttpClient));
            }
            else
            {
                await Assert.ThrowsAnyAsync<HttpRequestException>(async () =>
                {
                    await TestApiAgainstAccessToken<bool>(accessToken,
                        $"{TestApiPath}/me/is-admin",
                        tester.PayTester.HttpClient);
                });
            }

            TestLogs.LogInformation("Testing CanModifyServer expectation met");
        }

        private async Task<T> TestApiAgainstAccessToken<T>(string apikey, string url, HttpClient client)
        {
            var uri = new Uri(client.BaseAddress!, url);
            var httpRequest = new HttpRequestMessage(HttpMethod.Get, uri);
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("token", apikey);
            TestLogs.LogInformation($"Testing {uri}");
            var result = await client.SendAsync(httpRequest);
            TestLogs.LogInformation($"Testing {uri} status: {result.StatusCode}");
            result.EnsureSuccessStatusCode();

            var rawJson = await result.Content.ReadAsStringAsync();
            TestLogs.LogInformation($"Testing {uri} result: {rawJson}");
            if (typeof(T).IsPrimitive || typeof(T) == typeof(string))
            {
                return (T)Convert.ChangeType(rawJson, typeof(T));
            }

            return JsonConvert.DeserializeObject<T>(rawJson);
        }

        private async Task<APIKeyRepository.Selector.ByApiKey> GetAccessTokenFromCallbackResult(PlaywrightTester tester)
        {
            var source = await tester.Page.Locator("body").TextContentAsync();
            var json = JObject.Parse(source ?? "{}");
            return new(json.GetValue("apiKey")!.Value<string>());
        }
    }

    [Route("api/test/apikey")]
    [ApiController]
    [Authorize(AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
    [EnableCors(CorsPolicies.All)]
    public class GreenfieldTestApiKeyController(
        UserManager<ApplicationUser> userManager,
        GreenfieldStoresController greenfieldStoresController)
        : ControllerBase
    {
        [HttpGet("anonymous")]
        [AllowAnonymous]
        public string Anonymous() => "public";

        [HttpGet("mixed-auth")]
        [Authorize(AuthenticationSchemes = AuthenticationSchemes.Cookie + "," + AuthenticationSchemes.GreenfieldAPIKeys)]
        public string MixedAuthentication() => User.GetId();

        [HttpGet("me/id")]
        [Authorize(Policy = Policies.CanViewProfile, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public string GetCurrentUserId() => User.GetId();

        [HttpGet("me")]
        [Authorize(Policy = Policies.CanViewProfile, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public async Task<ApplicationUser> GetCurrentUser()
        {
            return await userManager.GetUserAsync(User);
        }

        [HttpGet("me/is-admin")]
        [Authorize(Policy = Policies.CanModifyServerSettings, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public bool AmIAnAdmin()
        {
            return true;
        }

        [HttpGet("me/stores")]
        [Authorize(Policy = Policies.CanViewStoreSettings, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public async Task<BTCPayServer.Client.Models.StoreData[]> GetCurrentUserStores()
        {
            var storesData = HttpContext.GetStoresData();
            var stores = new List<Client.Models.StoreData>();
            foreach (var storeData in storesData)
            {
                stores.Add(await greenfieldStoresController.FromModel(storeData));
            }

            return stores.ToArray();
        }

        [HttpGet("me/stores/{storeId}/can-view")]
        [Authorize(Policy = Policies.CanViewStoreSettings,
            AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public bool CanViewStore(string storeId)
        {
            return true;
        }

        [HttpGet("me/stores/{storeId}/can-edit")]
        [Authorize(Policy = Policies.CanModifyStoreSettings,
            AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public bool CanEditStore(string storeId)
        {
            return true;
        }
    }

    public class UITestApiKeyController : Controller
    {
        [HttpPost]
        [Route("postredirect-callback-test")]
        [IgnoreAntiforgeryToken]
        public ActionResult PostRedirectCallbackTestpage(IFormCollection data)
        {
            var list = data.Keys.Aggregate(new Dictionary<string, string>(), (res, key) =>
            {
                res.Add(key, data[key]);
                return res;
            });
            return Json(list);
        }
    }
}
