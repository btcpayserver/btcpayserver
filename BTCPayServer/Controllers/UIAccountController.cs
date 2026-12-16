using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Security.Claims;
using System.Threading.Tasks;
using BTCPayServer;
using BTCPayServer.Abstractions.Constants;
using BTCPayServer.Abstractions.Extensions;
using BTCPayServer.Abstractions.Models;
using BTCPayServer.Controllers;
using BTCPayServer.Data;
using BTCPayServer.Events;
using BTCPayServer.Fido2;
using BTCPayServer.Fido2.Models;
using BTCPayServer.Filters;
using BTCPayServer.Logging;
using BTCPayServer.Models;
using BTCPayServer.Models.AccountViewModels;
using BTCPayServer.Services;
using BTCPayServer.Plugins.Emails.Services;
using BTCPayServer.Plugins.Impersonation;
using BTCPayServer.Security;
using Fido2NetLib;
using JetBrains.Annotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using NBitcoin.DataEncoders;
using Newtonsoft.Json;
using NicolasDorier.RateLimits;

namespace BTCPayServer.Controllers
{
    [Authorize(AuthenticationSchemes = AuthenticationSchemes.Cookie)]
    [DisableableUI]
    public class UIAccountController(
        UserLoginCodeService userLoginCodeService,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        SignInManager<ApplicationUser> signInManager,
        IClaimsTransformation claimsTransformation,
        IAuthorizationService authorizationService,
        PoliciesSettings policiesSettings,
        SettingsRepository settingsRepository,
        Configuration.BTCPayServerOptions options,
        BTCPayServerEnvironment btcPayServerEnvironment,
        EventAggregator eventAggregator,
        Fido2Service fido2Service,
        LnurlAuthService lnurlAuthService,
        EmailSenderFactory emailSenderFactory,
        CallbackGenerator callbackGenerator,
        IStringLocalizer stringLocalizer,
        ViewLocalizer viewLocalizer,
        UserService userService,
        Logs logs,
        BTCPayServerSecurityStampValidator.SecurityStampInvalidator securityStampInvalidator)
        : Controller
    {
        readonly ILogger _logger = logs.PayServer;

        public PoliciesSettings PoliciesSettings { get; } = policiesSettings;
        public EmailSenderFactory EmailSenderFactory { get; } = emailSenderFactory;
        public IStringLocalizer StringLocalizer { get; } = stringLocalizer;
        public Logs Logs { get; } = logs;

        [TempData]
        public string ErrorMessage
        {
            get;
            set;
        }

        [HttpGet("/cheat/permissions")]
        [HttpGet("/cheat/permissions/stores/{storeId}")]
        [CheatModeRoute]
        public async Task<IActionResult> CheatPermissions([FromServices] PermissionService permissionService, string storeId = null)
        {
            var vm = new CheatPermissionsViewModel();
            vm.StoreId = storeId;
            var results = new List<(string, AuthorizationResult)>();
            // Authorization handlers update HttpContext.Items, which is not thread-safe.
            foreach (var p in permissionService.Definitions.Values)
            {
                results.Add((p.Policy, await authorizationService.AuthorizeAsync(User, storeId, new PolicyRequirement(p.Policy))));
                results.Add((p.Policy + ":", await authorizationService.AuthorizeAsync(User, storeId, new PolicyRequirement(p.Policy, requireUnscoped: true))));
            }

            results = results.OrderBy(r => r.Item1).ToList();
            vm.Permissions = results.ToArray();
            return View(vm);
        }

        [HttpGet("/login")]
        [AllowAnonymous]
        public async Task<IActionResult> Login(string returnUrl = null, string email = null)
        {
            var allowRedirect =
                (email is null && User.Identity?.IsAuthenticated is true) ||
                (email is not null && User.FindFirst(ClaimTypes.Email)?.Value == email);

            if (allowRedirect)
                return RedirectToLocal(returnUrl);

            // Clear the existing external cookie to ensure a clean login process
            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);

            if (!CanLoginOrRegister())
            {
                SetInsecureFlags();
            }

            ViewData["ReturnUrl"] = returnUrl;
            return View(new LoginViewModel { Email = email });
        }

        [HttpGet("/login/code")]
        [AllowAnonymous]
        public IActionResult LoginCode(string returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;
            return View();
        }

        [HttpPost("/login/code")]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        [RateLimitsFilter(ZoneLimits.Login, Scope = RateLimitsScope.RemoteAddress)]
        public async Task<IActionResult> LoginCode([FromForm] string loginCode, string returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated is true)
                return RedirectToLocal(returnUrl);
            if (!CanLoginOrRegister())
                return RedirectToAction(nameof(Login));

            // The in-app camera posts the complete QR URL, while a browser posts just the fragment's code.
            if (Uri.TryCreate(loginCode, UriKind.Absolute, out var uri))
            {
                Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Fragment.TrimStart('#')).TryGetValue("loginCode", out var code);
                loginCode = code;
                if (string.IsNullOrEmpty(returnUrl) &&
                    Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query).TryGetValue("returnUrl", out var url))
                    returnUrl = url;
            }

            var grant = userLoginCodeService.Redeem(loginCode);
            var user = await GetLoginCodeUser(grant);
            ModelState.Clear();
            ViewData["ReturnUrl"] = returnUrl;
            if (user is null)
            {
                ModelState.AddModelError(string.Empty, StringLocalizer["Invalid login attempt."]);
                return View(nameof(Login), new LoginViewModel());
            }

            return View("LoginWithLoginCode", new LoginViewModel
            {
                Email = user.Email,
                LoginCode = userLoginCodeService.BeginConfirmation(grant, HttpContext.Session)
            });
        }

        private UserService.CanLoginContext CreateLoginContext(ApplicationUser user)
            => new(user, StringLocalizer, viewLocalizer, this.HttpContext.Request.GetRequestBaseUrl());

        [HttpPost("/login")]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        [RateLimitsFilter(ZoneLimits.Login, Scope = RateLimitsScope.RemoteAddress)]
        public async Task<IActionResult> Login(LoginViewModel model, string returnUrl = null)
        {
            if (!CanLoginOrRegister())
            {
                return RedirectToAction("Login");
            }

            ViewData["ReturnUrl"] = returnUrl;
            // Require the user to pass basic checks (approval, confirmed email, not disabled) before they can log on
            ApplicationUser user = null;
            bool bypass2fa = false;
            bool success = false;
            var session = new LoginSession()
            {
                RememberMe = model.RememberMe,
                AuthenticationMethod = model.Method,
                ReturnUrl = returnUrl
            };

            if (model.Method == "Passkey" && model.PasskeyResponse is not null && GetAssertionOptions("PASSKEY") is {} assertionOptions)
            {
                 var passKeyResult = await fido2Service.CompleteLogin(null, model.PasskeyResponse, assertionOptions, true);
                if (passKeyResult is Fido2Service.LoginResult.Success { UserId: { } passkeyUserId } &&
                    await userManager.FindByIdAsync(passkeyUserId) is { } u)
                {
                    user = u;
                    ModelState.Remove(nameof(model.Email));
                    model.Email = user.Email;
                    HttpContext.Session.Remove("PASSKEY");
                    bypass2fa = true;
                    success = true;
                }
                else if (passKeyResult is Fido2Service.LoginResult.Failed e)
                {
                  ModelState.AddModelError(string.Empty, e.Reason);
                  return View(model);
                }
            }

            if (model.Method == "Password")
            {
                user = await userManager.FindByEmailAsync(model.Email ?? "");
                success = user is not null &&
                          (await signInManager.CheckPasswordSignInAsync(user, model.Password ?? "", true)).Succeeded;
            }

            if (model.Method == "LoginCode" && model.LoginCode is not null)
            {
                if (User.Identity?.IsAuthenticated is true)
                    return RedirectToLocal(returnUrl);
                session.ExpiresUtc = DateTimeOffset.UtcNow.AddDays(1.0);

                user = await GetLoginCodeUser(userLoginCodeService.Confirm(model.LoginCode, HttpContext.Session));
                if (user is not null)
                {
                    success = true;
                    bypass2fa = true;
                }
            }

            if (user is not null && await userManager.IsLockedOutAsync(user))
                return LockoutView(user);

            var errorMessage = StringLocalizer["Invalid login attempt."].Value;
            if (!success || user is null)
            {
                ModelState.AddModelError(string.Empty, errorMessage!);
                return View(model);
            }

            if (bypass2fa)
            {
                return await RedirectLoginSuccess(user, session);
            }
            else if (model.Method == "Password")
            {
                // The password has already been checked.
                var hasTwofactor = await signInManager.IsTwoFactorEnabledAsync(user);
                if (hasTwofactor)
                {
                    session.Store(HttpContext.Session);
                    await signInManager.TwoFactorSignInAsync(user);
                    return RedirectToSecondaryLogin();
                }
                else
                {
                    return await RedirectLoginSuccess(user, session);
                }
            }
            return View(model);
        }

        private async Task<ApplicationUser> GetLoginCodeUser(UserLoginCodeService.Grant grant)
        {
            if (grant is null)
                return null;

            var issuer = await userManager.FindByIdAsync(grant.IssuerId);
            if (issuer?.SecurityStamp is null || issuer.SecurityStamp != grant.IssuerStamp ||
                !await userService.CanLogin(CreateLoginContext(issuer)))
                return null;

            // Rebuild the issuer's current cookie claims; the receiving browser is anonymous.
            var principal = await claimsTransformation.TransformAsync(await signInManager.CreateUserPrincipalAsync(issuer));
            var permission = new PolicyRequirement(ImpersonationPlugin.CanImpersonateUser);
            if (!(await authorizationService.AuthorizeAsync(principal, grant.UserId, permission)).Succeeded)
                return null;

            var target = grant.UserId == issuer.Id ? issuer : await userManager.FindByIdAsync(grant.UserId);
            return target?.SecurityStamp is not null && target.SecurityStamp == grant.UserStamp ? target : null;
        }

        public class LoginSession
        {
            public void Store(ISession session)
            {
                var str = JsonConvert.SerializeObject(this, new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore });
                session.SetString("LoginSession", str);
            }
            public static LoginSession Load(ISession session)
            {
                var str = session.GetString("LoginSession");
                if (str == null)
                    return new();
                return JsonConvert.DeserializeObject<LoginSession>(str);
            }

            public string AuthenticationMethod { get; set; } = AuthenticationSchemes.LimitedLogin;
            public bool RememberMe { get; set; }
            public string ReturnUrl { get; set; }
            [JsonConverter(typeof(NBitcoin.JsonConverters.DateTimeToUnixTimeConverter))]
            public DateTimeOffset? ExpiresUtc { get; set; }

            public void Clear(ISession session)
            {
                session.Remove("LoginSession");
            }

            public AuthenticationProperties ToAuthenticationProperties(bool limitedLogin)
            => new()
            {
                ExpiresUtc = limitedLogin ? DateTimeOffset.UtcNow.AddMinutes(15) : ExpiresUtc,
                AllowRefresh = !limitedLogin,
                IsPersistent = RememberMe
            };
        }

        private RedirectToActionResult RedirectToSecondaryLogin()
        => RedirectToAction(nameof(SecondaryLogin));

        [HttpGet("login/second-login")]
        [AllowAnonymous]
        public async Task<IActionResult> SecondaryLogin()
        {
            var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
            if (user is null)
                return Forbid();

            var vm = new SecondaryLoginViewModel();
            if (!btcPayServerEnvironment.IsSecure(HttpContext))
                return View("SecondaryLogin", vm);


            var fidoOptions = await fido2Service.RequestLogin(user.Id);
            if (fidoOptions is not null)
            {
                vm.LoginWithFido2ViewModel = new LoginWithFido2ViewModel()
                {
                    Data = fidoOptions.ToJson()
                };
                HttpContext.Session.SetString("FIDO", fidoOptions.ToJson());
            }

            var r = await lnurlAuthService.RequestLogin(user.Id);
            if (r is not null)
            {
                vm.LoginWithLNURLAuthViewModel = new LoginWithLNURLAuthViewModel
                {
                    LNURLEndpoint = new Uri(callbackGenerator.ForLNUrlAuth(user, r))
                };
            }

            if (await userManager.IsAuthenticatorConfigured(user))
            {
                vm.LoginWithAuthenticator = new LoginWithAuthenticatorModel();
            }
            return View("SecondaryLogin", vm);
        }

        [HttpPost("/login/lnurlauth")]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LoginWithLNURLAuth(LoginWithLNURLAuthViewModel viewModel)
        {
            var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
            if (!CanLoginOrRegister() || user is null)
            {
                return RedirectToAction("Login");
            }
            if (await userManager.IsLockedOutAsync(user))
                return LockoutView(user);
            var session = LoginSession.Load(HttpContext.Session);

            var errorMessage = StringLocalizer["Invalid login attempt."].Value;
            try
            {
                var k1 = Encoders.Hex.DecodeData(viewModel.LNURLEndpoint.ParseQueryString().Get("k1"));
                if (lnurlAuthService.FinalLoginStore.TryRemove(user.Id, out var challenge) &&
                    challenge.IsValid(user) && challenge.K1.SequenceEqual(k1))
                {
                    lnurlAuthService.FinalLoginStore.TryRemove(user.Id, out _);
                    return await RedirectLoginSuccess(user, session);
                }
            }
            catch (Exception e)
            {
                errorMessage = e.Message;
            }

            if (!string.IsNullOrEmpty(errorMessage))
            {
                TempData.SetStatusMessageModel(new StatusMessageModel
                {
                    Severity = StatusMessageModel.StatusSeverity.Error,
                    Message = errorMessage
                });
            }
            return RedirectToSecondaryLogin();
        }

        [HttpPost("/login/passkey/options")]
        [AllowAnonymous]
        public async Task<IActionResult> GetPasskeyOptions()
        {
            if (!CanLoginOrRegister())
                return BadRequest("Insecure connection");
            if (!btcPayServerEnvironment.IsSecure(HttpContext))
                return BadRequest("WebAuthn requires a secure connection");
            var o = await fido2Service.RequestLogin(null);
            if (o is null)
                return BadRequest("Passkey is not supported");
            HttpContext.Session.SetString("PASSKEY", o.ToJson());
            return Ok(o.ToJson());
        }

        AssertionOptions GetAssertionOptions(string key)
        {
            var result = HttpContext.Session.GetString(key);
            return result is null ? null : AssertionOptions.FromJson(result);
        }

        [HttpPost("/login/fido2")]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LoginWithFido2(LoginWithFido2ViewModel viewModel)
        {
            var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
            var assertionOptions = user is null ? null : GetAssertionOptions("FIDO");
            if (!CanLoginOrRegister() || assertionOptions is null)
            {
                return RedirectToAction("Login");
            }
            if (await userManager.IsLockedOutAsync(user))
                return LockoutView(user);

            var session = LoginSession.Load(HttpContext.Session);


            var errorMessage = "Invalid login attempt.";
            var loginResult = await fido2Service.CompleteLogin(user.Id, viewModel.Response, assertionOptions, false);
            if (loginResult is Fido2Service.LoginResult.Success)
            {
                HttpContext.Session.Remove("FIDO");
                return await RedirectLoginSuccess(user, session);
            }
            else if (loginResult is Fido2Service.LoginResult.Failed e)
            {
                errorMessage = e.Reason;
            }

            if (!string.IsNullOrEmpty(errorMessage))
            {
                TempData.SetStatusMessageModel(new StatusMessageModel
                {
                    Severity = StatusMessageModel.StatusSeverity.Error,
                    Message = errorMessage
                });
            }

            viewModel.Response = null;
            return RedirectToSecondaryLogin();
        }

        [HttpGet("/login/authenticator")]
        [AllowAnonymous]
        public async Task<IActionResult> LoginWithAuthenticator()
        {
            if (!CanLoginOrRegister())
            {
                return RedirectToAction("Login");
            }

            var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
            if (user == null)
                return Forbid();

            return RedirectToSecondaryLogin();
        }

        [HttpPost("/login/authenticator")]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LoginWithAuthenticator(LoginWithAuthenticatorModel model)
        {
            var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
            if (!CanLoginOrRegister() || user is null || !await userManager.IsAuthenticatorConfigured(user))
            {
                return RedirectToAction("Login");
            }
            if (await userManager.IsLockedOutAsync(user))
                return LockoutView(user);

            var session = LoginSession.Load(HttpContext.Session);

            var authenticatorCode = (model?.TwoFactorCode ?? "") .Replace(" ", string.Empty, StringComparison.InvariantCulture)
                .Replace("-", string.Empty, StringComparison.InvariantCulture);
            var success = await userManager.VerifyTwoFactorTokenAsync(user, signInManager.Options.Tokens.AuthenticatorTokenProvider, authenticatorCode);
            // A successful guess must also win the concurrency check, or parallel guesses bypass lockout.
            var attemptResult = success ? await userManager.UpdateAsync(user) : await userManager.AccessFailedAsync(user);
            if (!attemptResult.Succeeded)
                return new TooManyRequestsResult(ZoneLimits.Login);
            if (success)
            {
                return await RedirectLoginSuccess(user, session);
            }

            TempData.SetStatusMessageModel(new StatusMessageModel
            {
                Severity = StatusMessageModel.StatusSeverity.Error,
                Message = StringLocalizer["Invalid authenticator code."]
            });

            return RedirectToSecondaryLogin();
        }

        private async Task<IActionResult> RedirectLoginSuccess(ApplicationUser user, LoginSession session)
        {
            await this.HttpContext.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
            session.Clear(HttpContext.Session);

            var loginContext = this.CreateLoginContext(user);
            if (!await userService.CanLogin(loginContext))
            {
                if (!user.AccessRestrictions.Exists(restriction => restriction.Type == UserAccessRestrictionConstants.Administrative))
                {
                    await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                    signInManager.AuthenticationScheme = AuthenticationSchemes.LimitedLogin;
                    await signInManager.SignInAsync(user, session.ToAuthenticationProperties(true), session.AuthenticationMethod);

                    if (loginContext.FailedRedirectUrl is { } url)
                        return Redirect(url);
                }

                TempData.SetStatusLoginResult(loginContext);
                return RedirectToAction(nameof(Login), new { returnUrl = session.ReturnUrl });
            }
            else
            {
                await HttpContext.SignOutAsync(AuthenticationSchemes.LimitedLogin);
                await signInManager.SignInAsync(user, session.ToAuthenticationProperties(false), session.AuthenticationMethod);
                if (await userManager.IsInRoleAsync(user, Roles.ServerAdmin))
                {
                    var serverSettings = await settingsRepository.GetSettingAsync<ServerSettings>() ?? new ServerSettings();
                    if (string.IsNullOrWhiteSpace(serverSettings.BaseUrl))
                    {
                        serverSettings.UpdateBaseUrl(Request.GetRequestBaseUrl());
                        await settingsRepository.UpdateSetting(serverSettings);
                    }
                }
            }
            await userManager.ResetAccessFailedCountAsync(user);
            return RedirectToLocal(session.ReturnUrl);
        }

        private IActionResult LockoutView(ApplicationUser user) => View("Lockout", user);

        [HttpGet("/register")]
        [AllowAnonymous]
        public IActionResult Register(string returnUrl = null)
        {
            if (!CanLoginOrRegister())
            {
                SetInsecureFlags();
            }

            if (PoliciesSettings.LockSubscription && !User.IsInRole(Roles.ServerAdmin))
                return RedirectToAction(nameof(UIHomeController.Index), "UIHome");

            if (!string.IsNullOrWhiteSpace(PoliciesSettings.RegisterPageRedirect))
            {
                return Redirect(HttpContext.Request.GetAbsoluteUri(PoliciesSettings.RegisterPageRedirect));
            }

            ViewData["ReturnUrl"] = returnUrl;
            return View();
        }

        [HttpPost("/register")]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        [RateLimitsFilter(ZoneLimits.Register, Scope = RateLimitsScope.RemoteAddress)]
        public async Task<IActionResult> Register(RegisterViewModel model, string returnUrl = null)
        {
            if (!CanLoginOrRegister())
                return RedirectToAction(nameof(Register));
            var r = Register(returnUrl);
            if (r is not ViewResult)
                return r;

            var policies = await settingsRepository.GetSettingAsync<PoliciesSettings>() ?? new PoliciesSettings();
            if (ModelState.IsValid)
            {
                var anyAdmin = (await userManager.GetUsersInRoleAsync(Roles.ServerAdmin)).Any();
                var isFirstAdmin = !anyAdmin || (model.IsAdmin && options.CheatMode);
                var user = new ApplicationUser
                {
                    UserName = model.Email,
                    Email = model.Email,
                    RequiresEmailConfirmation = policies.RequiresConfirmedEmail,
                    RequiresApproval = policies.RequiresUserApproval,
                    Created = DateTimeOffset.UtcNow,
                    Approved = isFirstAdmin // auto-approve first admin
                };
                var result = await userManager.CreateAsync(user, model.Password);
                if (result.Succeeded)
                {
                    if (isFirstAdmin)
                    {
                        await roleManager.CreateAsync(new IdentityRole(Roles.ServerAdmin));
                        await userManager.AddToRoleAsync(user, Roles.ServerAdmin);
                        var settings = await settingsRepository.GetSettingAsync<ThemeSettings>() ?? new ThemeSettings();
                        settings.FirstRun = false;
                        await settingsRepository.UpdateSetting(settings);
                        await settingsRepository.FirstAdminRegistered(policies, options.UpdateUrl != null, options.DisableRegistration, Logs);
                        RegisteredAdmin = true;
                    }

                    eventAggregator.Publish(await UserEvent.Registered.Create(user, null, callbackGenerator));
                    RegisteredUserId = user.Id;

                    TempData[WellKnownTempData.SuccessMessage] = StringLocalizer["Account created."].Value;

                    return await RedirectLoginSuccess(user, new UIAccountController.LoginSession()
                    {
                        ReturnUrl = returnUrl,
                    });
                }
                else
                {
                    AddErrors(result);
                }
            }

            // If we got this far, something failed, redisplay form
            return View(model);
        }

        // Properties used by tests
        public string RegisteredUserId { get; set; }
        public bool RegisteredAdmin { get; set; }

        [HttpPost("/logout")]
        [Authorize(AuthenticationSchemes = AuthenticationSchemes.LimitedLogin)]
        public async Task<IActionResult> Logout()
        {
            await signInManager.SignOutAsync();
            await HttpContext.SignOutAsync(AuthenticationSchemes.LimitedLogin);
            HttpContext.DeleteUserPrefsCookie();
            return RedirectToAction(nameof(Login));
        }

        [HttpGet("/register/confirm-email")]
        [AllowAnonymous]
        public async Task<IActionResult> ConfirmEmail(string userId, string code)
        {
            if (userId == null || code == null)
            {
                return RedirectToAction(nameof(UIHomeController.Index), "UIHome");
            }

            var user = await userManager.FindByIdAsync(userId);
            if (user == null)
                return NotFound();

            var result = await userManager.ConfirmEmailAsync(user, code);
            if (!result.Succeeded)
                return View("Error", new ErrorViewModel()
                {
                    Error = result.Errors.FirstOrDefault()?.Code,
                    ErrorDescription = result.Errors.FirstOrDefault()?.Description
                });

            var approvalLink = callbackGenerator.ForApproval(user);
            eventAggregator.Publish(new UserEvent.ConfirmedEmail(user, approvalLink));

            var hasPassword = await userManager.HasPasswordAsync(user);
            if (hasPassword)
            {
                TempData.SetStatusMessageModel(new StatusMessageModel
                {
                    Severity = StatusMessageModel.StatusSeverity.Success,
                    Message = StringLocalizer["Your email has been confirmed."].Value
                });
                return RedirectToAction(nameof(Login), new { email = user.Email });
            }

            TempData.SetStatusMessageModel(new StatusMessageModel
            {
                Severity = StatusMessageModel.StatusSeverity.Info,
                Message = StringLocalizer["Your email has been confirmed. Please set your password."].Value
            });
            return await RedirectToSetPassword(user);
        }

        [HttpGet("/login/forgot-password")]
        [AllowAnonymous]
        public ActionResult ForgotPassword()
        {
            return View();
        }

        [HttpPost("/login/forgot-password")]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        [RateLimitsFilter(ZoneLimits.ForgotPassword, Scope = RateLimitsScope.RemoteAddress)]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            if (ModelState.IsValid && await EmailSenderFactory.IsComplete())
            {
                var user = await userManager.FindByEmailAsync(model.Email);
                var loginContext = CreateLoginContext(user);
                if (!await userService.CanLogin(loginContext))
                {
                    return RedirectToAction(nameof(ForgotPasswordConfirmation));
                }

                var callbackUri = await callbackGenerator.ForPasswordReset(user);
                eventAggregator.Publish(new UserEvent.PasswordResetRequested(user, callbackUri));
                return RedirectToAction(nameof(ForgotPasswordConfirmation));
            }

            // If we got this far, something failed, redisplay form
            return View(model);
        }

        [HttpGet("/login/forgot-password/confirm")]
        [AllowAnonymous]
        public ActionResult ForgotPasswordConfirmation()
        {
            return View();
        }

        [HttpGet("/login/set-password")]
        [AllowAnonymous]
        public async Task<IActionResult> SetPassword(string code = null, string userId = null, string email = null)
        {
            if (code == null)
            {
                throw new ApplicationException("A code must be supplied for this action.");
            }

            var user = string.IsNullOrEmpty(userId) ? null : await userManager.FindByIdAsync(userId);
            if (user != null && !await IsValidPasswordResetCode(user, code))
                user = null;
            var hasPassword = user != null && await userManager.HasPasswordAsync(user);
            if (!string.IsNullOrEmpty(userId))
            {
                ModelState.Remove(nameof(email));
                email = user?.Email;
            }

            return View(new SetPasswordViewModel
            {
                Code = code,
                Email = email,
                EmailSetInternally = !string.IsNullOrEmpty(email),
                HasPassword = hasPassword
            });
        }

        [HttpPost("/login/set-password")]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetPassword(SetPasswordViewModel model, string returnUrl = null)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var user = await userManager.FindByEmailAsync(model.Email);
            if (user is null || !await IsValidPasswordResetCode(user, model.Code))
            {
                AddErrors(IdentityResult.Failed(userManager.ErrorDescriber.InvalidToken()));
                return View(model);
            }
            var hasPassword = await userManager.HasPasswordAsync(user);
            var needsInitialPassword = !await userManager.HasPasswordAsync(user);
            // Let unapproved users set a password. Otherwise, don't reveal that the user does not exist.
            var loginContext = CreateLoginContext(user);
            if (!await userService.CanLogin(loginContext) && !needsInitialPassword)
            {
                TempData.SetStatusLoginResult(loginContext);
                return RedirectToAction(nameof(Login));
            }

            var result = await userManager.ResetPasswordAsync(user!, model.Code, model.Password);
            if (result.Succeeded)
            {
                securityStampInvalidator.Invalidate(user.Id);
                TempData.SetStatusMessageModel(new StatusMessageModel
                {
                    Severity = StatusMessageModel.StatusSeverity.Success,
                    Message = hasPassword
                        ? StringLocalizer["Password successfully set."].Value
                        : StringLocalizer["Account successfully created."].Value
                });

                // see if we can sign in user after accepting an invitation and setting the password
                loginContext = CreateLoginContext(user);
                if (needsInitialPassword && await userService.CanLogin(loginContext))
                {
                    var signInResult = await signInManager.PasswordSignInAsync(user.Email!, model.Password, true, true);
                    await userManager.UnsetInvitationTokenAsync(user.Id);
                    if (signInResult.Succeeded)
                    {
                        return RedirectToLocal(returnUrl);
                    }
                }

                return RedirectToAction(nameof(Login));
            }

            AddErrors(result);
            model.HasPassword = await userManager.HasPasswordAsync(user);
            return View(model);
        }

        [AllowAnonymous]
        [HttpGet("/invite/{userId}/{code}")]
        public async Task<IActionResult> AcceptInvite(string userId, string code)
        {
            if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(code))
            {
                return NotFound();
            }

            var user = await userManager.FindByInvitationTokenAsync(userId, Uri.UnescapeDataString(code));
            if (user == null)
            {
                return NotFound();
            }

            var requiresEmailConfirmation = user.RequiresEmailConfirmation && !user.EmailConfirmed;
            var requiresSetPassword = !await userManager.HasPasswordAsync(user);
            if (requiresEmailConfirmation)
            {
                return await RedirectToConfirmEmail(user);
            }

            if (requiresSetPassword)
            {
                TempData.SetStatusMessageModel(new StatusMessageModel
                {
                    Severity = StatusMessageModel.StatusSeverity.Info,
                    Message = StringLocalizer["Invitation accepted. Please set your password."].Value
                });
                return await RedirectToSetPassword(user);
            }

            // Inform user that a password has been set on account creation
            TempData.SetStatusMessageModel(new StatusMessageModel
            {
                Severity = StatusMessageModel.StatusSeverity.Info,
                Message = StringLocalizer["Your password has been set by the user who invited you."].Value
            });
            await userManager.UnsetInvitationTokenAsync(user.Id);
            return RedirectToAction(nameof(Login), new { email = user.Email });
        }

        private async Task<IActionResult> RedirectToConfirmEmail(ApplicationUser user)
        {
            var code = await userManager.GenerateEmailConfirmationTokenAsync(user);
            return RedirectToAction(nameof(ConfirmEmail), new { userId = user.Id, code });
        }

        private async Task<IActionResult> RedirectToSetPassword(ApplicationUser user)
        {
            var code = await userManager.GeneratePasswordResetTokenAsync(user);
            return RedirectToAction(nameof(SetPassword), new { userId = user.Id, email = user.Email, code });
        }

        #region Helpers

        private Task<bool> IsValidPasswordResetCode(ApplicationUser user, string code)
            => string.IsNullOrEmpty(code) ? Task.FromResult(false) :
                userManager.VerifyUserTokenAsync(user, userManager.Options.Tokens.PasswordResetTokenProvider,
                    UserManager<ApplicationUser>.ResetPasswordTokenPurpose, code);

        private void AddErrors(IdentityResult result)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
        }

        private IActionResult RedirectToLocal(string returnUrl = null)
        {
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            // After login, if there is an app on "/", we should redirect to BTCPay explicit home route, and not to the app.
            if (PoliciesSettings.RootAppId is not null && PoliciesSettings.RootAppType is not null)
                return RedirectToAction(nameof(UIHomeController.Home), "UIHome");

            if (PoliciesSettings.DomainToAppMapping is { } mapping)
            {
                var matchedDomainMapping = mapping.FirstOrDefault(item =>
                    item.Domain.Equals(HttpContext.Request.Host.Host, StringComparison.InvariantCultureIgnoreCase));
                if (matchedDomainMapping is not null)
                    return RedirectToAction(nameof(UIHomeController.Home), "UIHome");
            }

            return RedirectToAction(nameof(UIHomeController.Index), "UIHome");
        }

        private bool CanLoginOrRegister()
        {
            return btcPayServerEnvironment.IsDeveloping || btcPayServerEnvironment.IsSecure(HttpContext);
        }

        private void SetInsecureFlags()
        {
            TempData.SetStatusMessageModel(new StatusMessageModel
            {
                Severity = StatusMessageModel.StatusSeverity.Error,
                Message = StringLocalizer["You cannot login over an insecure connection. Please use HTTPS or Tor."].Value
            });

            ViewData["disabled"] = true;
        }

        #endregion
    }
}
