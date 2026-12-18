using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Constants;
using BTCPayServer.Abstractions.Contracts;
using BTCPayServer.Abstractions.Extensions;
using BTCPayServer.Abstractions.Form;
using BTCPayServer.Abstractions.Models;
using BTCPayServer.Abstractions.Services;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using BTCPayServer.Controllers;
using BTCPayServer.Data;
using BTCPayServer.Filters;
using BTCPayServer.Forms;
using BTCPayServer.Forms.Models;
using BTCPayServer.Models;
using BTCPayServer.Plugins.Crowdfund.Models;
using BTCPayServer.Plugins.Tax;
using BTCPayServer.Services;
using BTCPayServer.Services.Apps;
using BTCPayServer.Services.Invoices;
using BTCPayServer.Services.Rates;
using BTCPayServer.Services.Stores;
using BTCPayServer.Storage.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using NBitcoin;
using NBitcoin.DataEncoders;
using NBitpayClient;
using Newtonsoft.Json.Linq;
using NicolasDorier.RateLimits;
using CrowdfundResetEvery = BTCPayServer.Services.Apps.CrowdfundResetEvery;

namespace BTCPayServer.Plugins.Crowdfund.Controllers
{
    [Route("apps")]
    [Area(CrowdfundPlugin.Area)]
    public class UICrowdfundController(
        AppService appService,
        CurrencyNameTable currencies,
        EventAggregator eventAggregator,
        UriResolver uriResolver,
        StoreRepository storeRepository,
        FileService fileService,
        UIInvoiceController invoiceController,
        FormDataService formDataService,
        IStringLocalizer stringLocalizer,
        TaxRateResolver taxRateResolver, 
        CrowdfundAppType appType,
        Safe safe,
        IRateLimitService rateLimitService)
        : Controller
    {
        public FormDataService FormDataService { get; } = formDataService;
        public IStringLocalizer StringLocalizer { get; } = stringLocalizer;

        [HttpGet("/")]
        [HttpGet("/apps/{appId}/crowdfund")]
        [XFrameOptions(XFrameOptionsAttribute.XFrameOptions.Unset)]
        [DomainMappingConstraint(CrowdfundAppType.AppType)]
        [Storefront]
        public async Task<IActionResult> ViewCrowdfund(string appId)
        {
            var app = await appService.GetApp(appId, CrowdfundAppType.AppType, true);

            if (app == null)
                return NotFound();
            var settings = app.GetSettings<CrowdfundSettings>();

            var isAdmin = await appService.GetAppDataIfOwner(GetUserId(), appId, CrowdfundAppType.AppType) != null;

            var hasEnoughSettingsToLoad = !string.IsNullOrEmpty(settings.TargetCurrency);
            if (!hasEnoughSettingsToLoad)
            {
                if (!isAdmin)
                    return NotFound();

                return NotFound("A Target Currency must be set for this app in order to be loadable.");
            }
            var appInfo = await GetAppInfo(appId);

            if (settings.Enabled)
                return View("Public/ViewCrowdfund", appInfo);
            if (!isAdmin)
                return NotFound();

            return View("Public/ViewCrowdfund", appInfo);
        }

        [HttpPost("/")]
        [HttpPost("/apps/{appId}/crowdfund")]
        [XFrameOptions(XFrameOptionsAttribute.XFrameOptions.Unset)]
        [IgnoreAntiforgeryToken]
        [EnableCors(CorsPolicies.All)]
        [DomainMappingConstraint(CrowdfundAppType.AppType)]
        [Storefront]
        public async Task<IActionResult> ContributeToCrowdfund(string appId, ContributeToCrowdfund request, string formResponse = null, CancellationToken cancellationToken = default)
        {
            // Throttled here rather than with a filter, as CrowdfundHub.CreateInvoice and CrowdfundFormSubmit call this action directly
            if (await Throttle(cancellationToken))
                return new TooManyRequestsResult(ZoneLimits.PublicInvoices);

            var app = await appService.GetApp(appId, CrowdfundAppType.AppType, true);

            if (app == null)
                return NotFound();
            var settings = app.GetSettings<CrowdfundSettings>();

            var isAdmin = await appService.GetAppDataIfOwner(GetUserId(), appId, CrowdfundAppType.AppType) != null;

            if (!settings.Enabled && !isAdmin)
            {
                return NotFound("Crowdfund is not currently active");
            }

            if (request.Email?.Length > LengthLimits.MaxEmailLength)
                return NotFound("Email is too long");
            if (request.RedirectUrl?.Length > LengthLimits.MaxUrlLength)
                return NotFound("Redirect URL is too long");
            if (formResponse?.Length > LengthLimits.MaxCheckoutJsonLength)
                return NotFound("Form response is too long");

            var info = await GetAppInfo(appId);
            if (!isAdmin &&
                ((settings.StartDate.HasValue && DateTime.UtcNow < settings.StartDate) ||
                 (settings.EndDate.HasValue && DateTime.UtcNow > settings.EndDate) ||
                 (settings.EnforceTargetAmount &&
                  (info.Info.PendingProgressPercentage.GetValueOrDefault(0) +
                   info.Info.ProgressPercentage.GetValueOrDefault(0)) >= 100)))
            {
                return NotFound("Crowdfund is not currently active");
            }

            JObject formResponseJObject = null;
            var store = await appService.GetStore(app);
            decimal? price = request.Amount;
            var title = settings.Title;
            Dictionary<string, InvoiceSupportedTransactionCurrency> paymentMethods = null;
            if (!string.IsNullOrEmpty(request.ChoiceKey))
            {
                var choices = AppService.Parse(settings.PerksTemplate, false);
                AppItem choice = choices.FirstOrDefault(c => c.Id == request.ChoiceKey);
                if (choice == null)
                    return NotFound("Incorrect option provided");
                title = choice.Title;

                if (choice.PriceType == AppItemPriceType.Topup)
                {
                    price = null;
                }
                else
                {
                    if (choice.Price.HasValue)
                        price = choice.Price.Value;
                    if (request.Amount > price)
                        price = request.Amount;
                }
                if (choice.Inventory is <= 0)
                {
                    return NotFound("Option was out of stock");
                }
            }
            else
            {
                if (request.Amount < 0)
                {
                    return NotFound("Please provide an amount greater than 0");
                }

                price = request.Amount;
            }

            if (settings.FormId is not null)
            {
                var formData = await FormDataService.GetCheckoutForm(app.StoreDataId, settings.FormId);
                if (formData is not null)
                {
                    formResponseJObject = TryParseJObject(formResponse) ?? new JObject();
                    var form = Form.Parse(formData.Config);
                    FormDataService.SetValues(form, formResponseJObject);
                    var amtField = form.GetFieldByFullName($"{FormDataService.InvoiceParameterPrefix}amount");
                    if (amtField is null)
                    {
                        amtField = new Field
                        {
                            Name = $"{FormDataService.InvoiceParameterPrefix}amount",
                            Type = "hidden",
                            Constant = true
                        };
                        form.Fields.Add(amtField);
                    }
                    amtField.Value = price?.ToString(CultureInfo.InvariantCulture);
                    if (!FormDataService.Validate(form, ModelState))
                    {
                        // someone tried to bypass validation
                        return RedirectToAction(nameof(ViewCrowdfund), new { appId });
                    }
                    formResponseJObject = FormDataService.GetValues(form);

                    try
                    {
                        var invoiceRequest = FormDataService.GenerateInvoiceParametersFromForm(form);
                        if (invoiceRequest.Amount is not null)
                        {
                            price = invoiceRequest.Amount.Value;
                        }
                    }
                    catch (FormatException e)
                    {
                        return BadRequest(e.Message);
                    }
                }
            }

            if (!isAdmin && (settings.EnforceTargetAmount && info.TargetAmount.HasValue && price >
                             (info.TargetAmount - (info.Info.CurrentAmount + info.Info.CurrentPendingAmount))))
            {
                return NotFound("Contribution Amount is more than is currently allowed.");
            }

            try
            {
                var appPath = await appService.ViewLink(app);
                var appUrl = HttpContext.Request.GetAbsoluteUri(appPath);
                decimal? taxAmount = null;
                var storeRate = taxRateResolver.Resolve(store.GetStoreBlob(), settings.TaxRateId);
                if (storeRate != null && price is decimal p)
                {
                    var decimals = currencies.GetCurrencyData(settings.TargetCurrency, false)?.Divisibility ?? 2;
                    var result = TaxCalculator.Calculate(p, storeRate.Rate, taxIncluded: false, decimals);
                    price = result.PriceTaxIncluded;
                    taxAmount = result.Tax;
                }
                var invoice = await invoiceController.CreateInvoiceCoreRaw(new CreateInvoiceRequest()
                {
                    Amount = price,
                    Currency = settings.TargetCurrency,
                    Metadata = new InvoiceMetadata()
                    {
                        OrderId = AppService.GetRandomOrderId(),
                        ItemCode = request.ChoiceKey ?? string.Empty,
                        TaxIncluded = taxAmount,
                        ItemDesc = title,
                        BuyerEmail = request.Email
                    }.ToJObject(),
                    Checkout = new InvoiceDataBase.CheckoutOptions()
                    {
                        RedirectURL = request.RedirectUrl ?? appUrl,
                        PaymentMethods = paymentMethods?.Where(p => p.Value.Enabled)
                                                    .Select(p => p.Key).ToArray()
                    },
                    AdditionalSearchTerms = new[] { AppService.GetAppSearchTerm(app) }
                }, store, HttpContext.Request.GetAbsoluteRoot(),
                    new List<string> { AppService.GetAppInternalTag(appId) },
                    cancellationToken, entity =>
                    {
                        entity.NotificationURLTemplate = settings.NotificationUrl;
                        entity.FullNotifications = true;
                        entity.ExtendedNotifications = true;
                        entity.Metadata.OrderUrl = appUrl;
                        if (formResponseJObject is null)
                            return;
                        var meta = entity.Metadata.ToJObject();
                        meta.Merge(formResponseJObject);
                        entity.Metadata = InvoiceMetadata.FromJObject(meta);
                    });

                if (request.RedirectToCheckout)
                {
                    return this.RedirectToInvoiceCheckout(invoice.Id);
                }

                return Ok(invoice.Id);
            }
            catch (BitpayHttpException e)
            {
                return BadRequest(e.Message);
            }
        }

        private JObject TryParseJObject(string posData)
        {
            try
            {
                return JsonParser.ParseObject(posData);
            }
            catch
            {
            }
            return null;
        }

        [HttpGet("/apps/{appId}/crowdfund/form")]
        [IgnoreAntiforgeryToken]
        [XFrameOptions(XFrameOptionsAttribute.XFrameOptions.Unset)]
        [Storefront]
        public async Task<IActionResult> CrowdfundForm(string appId, decimal? amount=0, string choiceKey="")
        {
            var app = await appService.GetApp(appId, CrowdfundAppType.AppType);
            if (app == null)
                return NotFound();

            var settings = app.GetSettings<CrowdfundSettings>();
            var formData = await FormDataService.GetCheckoutForm(app.StoreDataId, settings.FormId);
            if (formData is null)
            {
                return RedirectToAction(nameof(ViewCrowdfund), new { appId });
            }

            var prefix = Encoders.Base58.EncodeData(RandomUtils.GetBytes(16)) + "_";
            var formParameters = new MultiValueDictionary<string, string>();
            var controller = nameof(UICrowdfundController).TrimEnd("Controller", StringComparison.InvariantCulture);
            var store = await appService.GetStore(app);
            var storeBlob = store.GetStoreBlob();
            var form = Form.Parse(formData.Config);
            form.ApplyValuesFromForm(Request.Query);
            var vm = new FormViewModel
            {
                StoreName = store.StoreName,
                StoreBranding = await StoreBrandingViewModel.CreateAsync(Request, uriResolver, storeBlob),
                FormName = formData.Name,
                Form = form,
                AspController = controller,
                AspAction = nameof(CrowdfundFormSubmit),
                RouteParameters = new Dictionary<string, string> { { "appId", appId }, { "amount", amount.ToString() }, { "choiceKey", choiceKey } },
                FormParameters = formParameters,
                FormParameterPrefix = prefix
            };

            return View("/Plugins/Forms/Views/View.cshtml", vm);
        }

        [HttpPost("/apps/{appId}/crowdfund/form/submit")]
        [IgnoreAntiforgeryToken]
        [XFrameOptions(XFrameOptionsAttribute.XFrameOptions.Unset)]
        [Storefront]
        public async Task<IActionResult> CrowdfundFormSubmit(string appId, decimal amount, string choiceKey, FormViewModel viewModel)
        {
            var app = await appService.GetApp(appId, CrowdfundAppType.AppType);
            if (app == null)
                return NotFound();

            var settings = app.GetSettings<CrowdfundSettings>();
            var formData = await FormDataService.GetCheckoutForm(app.StoreDataId, settings.FormId);
            if (formData is null)
            {
                return RedirectToAction(nameof(ViewCrowdfund));
            }
            var form = Form.Parse(formData.Config);
            var formFieldNames = form.GetAllFields().Select(tuple => tuple.FullName).Distinct().ToArray();

            // For unit testing
            if (Request.Headers.Count == 1)
            {
                Request.Headers.Add("Content-Type", "application/x-www-form-urlencoded");
            }
            var formParameters = Request.Form
                .Where(pair => pair.Key.StartsWith(viewModel.FormParameterPrefix))
                .ToDictionary(pair => pair.Key.Replace(viewModel.FormParameterPrefix, string.Empty), pair => pair.Value)
                .ToMultiValueDictionary(p => p.Key, p => p.Value.ToString());

            form.ApplyValuesFromForm(Request.Form.Where(pair => formFieldNames.Contains(pair.Key)));

            if (FormDataService.Validate(form, ModelState))
            {
                var appInfo = await GetAppInfo(appId);
                var req = new ContributeToCrowdfund()
                {
                    RedirectToCheckout = true,
                    Amount = amount == 0 ? null : amount,
                    ChoiceKey = choiceKey,
                    ViewCrowdfundViewModel = appInfo
                };

                return await ContributeToCrowdfund(appId, req, formResponse: FormDataService.GetValues(form).ToString());
            }

            viewModel.AspController = nameof(UICrowdfundController).TrimEnd("Controller", StringComparison.InvariantCulture);
            viewModel.AspAction = nameof(CrowdfundFormSubmit);
            viewModel.RouteParameters = new Dictionary<string, string> { { "appId", appId }, { "amount", amount.ToString() }, { "choiceKey", choiceKey } };
            viewModel.FormName = formData.Name;
            viewModel.Form = form;

            viewModel.FormParameters = formParameters;
            return View("/Plugins/Forms/Views/View.cshtml", viewModel);
        }

        [Authorize(Policy = Policies.CanViewStoreSettings, AuthenticationSchemes = AuthenticationSchemes.Cookie)]
        [HttpGet("{appId}/settings/crowdfund")]
        public async Task<IActionResult> UpdateCrowdfund(string appId)
        {
            var app = GetCurrentApp();
            if (app == null)
                return NotFound();

            var settings = app.GetSettings<CrowdfundSettings>();
            var store = await storeRepository.FindStore(app.StoreDataId);
            var resetEvery = Enum.GetName(typeof(CrowdfundResetEvery), settings.ResetEvery);

            var vm = new UpdateCrowdfundViewModel
            {
                Title = settings.Title,
                StoreId = app.StoreDataId,
                StoreName = app.StoreData?.StoreName,
                StoreDefaultCurrency = await GetStoreDefaultCurrentIfEmpty(app.StoreDataId, settings.TargetCurrency),
                AppName = app.Name,
                Archived = app.Archived,
                Enabled = settings.Enabled,
                EnforceTargetAmount = settings.EnforceTargetAmount,
                StartDate = settings.StartDate,
                HtmlMetaTags= settings.HtmlMetaTags,
                TargetCurrency = settings.TargetCurrency,
                MainImageUrl = settings.MainImageUrl == null ? null : await uriResolver.Resolve(Request.GetAbsoluteRootUri(), settings.MainImageUrl),
                Description = settings.Description,
                EndDate = settings.EndDate,
                TargetAmount = settings.TargetAmount,
                NotificationUrl = settings.NotificationUrl,
                Tagline = settings.Tagline,
                PerksTemplate = settings.PerksTemplate,
                SoundsEnabled = settings.SoundsEnabled,
                AnimationsEnabled = settings.AnimationsEnabled,
                ResetEveryAmount = settings.ResetEveryAmount,
                ResetEvery = resetEvery,
                IsRecurring = resetEvery != nameof(CrowdfundResetEvery.Never),
                UseAllStoreInvoices = app.TagAllInvoices,
                AppId = appId,
                SearchTerm = app.TagAllInvoices ? $"storeid:{app.StoreDataId}" : $"appid:{app.Id}",
                DisplayPerksRanking = settings.DisplayPerksRanking,
                DisplayPerksValue = settings.DisplayPerksValue,
                SortPerksByPopularity = settings.SortPerksByPopularity,
                Sounds = string.Join(Environment.NewLine, settings.Sounds),
                AnimationColors = string.Join(Environment.NewLine, settings.AnimationColors),
                FormId = settings.FormId,
                TaxRateId = settings.TaxRateId, 
                TaxRates = store?.GetStoreBlob().TaxRates ?? new()
            };
            return View("UpdateCrowdfund", vm);
        }

        [Authorize(Policy = Policies.CanModifyStoreSettings, AuthenticationSchemes = AuthenticationSchemes.Cookie)]
        [HttpPost("{appId}/settings/crowdfund")]
        public async Task<IActionResult> UpdateCrowdfund(string appId, UpdateCrowdfundViewModel vm,
            [FromForm] bool RemoveLogoFile = false)
        {
            var userId = GetUserId();
            if (userId is null)
                return NotFound();

            var app = GetCurrentApp();
            if (app == null)
                return NotFound();

            vm.AppId = app.Id;
            vm.StoreId = app.StoreDataId;
            vm.TargetCurrency = await GetStoreDefaultCurrentIfEmpty(app.StoreDataId, vm.TargetCurrency);
            if (currencies.GetCurrencyData(vm.TargetCurrency, false) == null)
                ModelState.AddModelError(nameof(vm.TargetCurrency), "Invalid currency");

            try
            {
                vm.PerksTemplate = AppService.SerializeTemplate(AppService.Parse(vm.PerksTemplate, true, true));
            }
            catch (Exception ex)
            {
                ModelState.AddModelError(nameof(vm.PerksTemplate), $"Invalid template: {ex.Message}");
            }
            if (vm.TargetAmount is decimal v && v == 0.0m)
            {
                vm.TargetAmount = null;
            }

            if (!vm.IsRecurring)
            {
                vm.ResetEvery = nameof(CrowdfundResetEvery.Never);
            }

            if (!Enum.TryParse<CrowdfundResetEvery>(vm.ResetEvery, out var resetEvery) || !Enum.IsDefined(resetEvery))
            {
                ModelState.AddModelError(nameof(vm.ResetEvery), "Invalid reset period");
                resetEvery = CrowdfundResetEvery.Never;
            }

            if (resetEvery != CrowdfundResetEvery.Never && !vm.StartDate.HasValue)
            {
                ModelState.AddModelError(nameof(vm.StartDate), "A start date is needed when the goal resets every X amount of time");
            }

            if (resetEvery != CrowdfundResetEvery.Never && vm.ResetEveryAmount <= 0)
            {
                ModelState.AddModelError(nameof(vm.ResetEveryAmount), "You must reset the goal at a minimum of 1");
            }

            if (resetEvery != CrowdfundResetEvery.Never && vm.StartDate is { } startDate && vm.ResetEveryAmount > 0 &&
                !CrowdfundSettings.TryGetNextResetDate(startDate, resetEvery, vm.ResetEveryAmount, out _))
            {
                ModelState.AddModelError(nameof(vm.ResetEveryAmount), "The reset interval exceeds the supported date range");
            }

            if (vm.StartDate != null && vm.EndDate != null && DateTime.Compare((DateTime)vm.StartDate, (DateTime)vm.EndDate) > 0)
            {
                ModelState.AddModelError(nameof(vm.EndDate), "End date cannot be before start date");
            }

            if (vm.DisplayPerksRanking)
            {
                vm.SortPerksByPopularity = true;
            }

            var parsedSounds = vm.Sounds?.Split(
                new[] { "\r\n", "\r", "\n" },
                StringSplitOptions.None
            ).Select(s => s.Trim()).ToArray();
            if (vm.SoundsEnabled && (parsedSounds == null || !parsedSounds.Any()))
            {
                vm.SoundsEnabled = false;
                parsedSounds = new CrowdfundSettings().Sounds;
            }

            var parsedAnimationColors = vm.AnimationColors?.Split(
                new[] { "\r\n", "\r", "\n" },
                StringSplitOptions.None
            ).Select(s => s.Trim()).ToArray();
            if (vm.AnimationsEnabled && (parsedAnimationColors == null || !parsedAnimationColors.Any()))
            {
                vm.AnimationsEnabled = false;
                parsedAnimationColors = new CrowdfundSettings().AnimationColors;
            }

            UploadImageResultModel imageUpload = null;
            if (vm.MainImageFile != null)
            {
                imageUpload = await fileService.UploadImage(vm.MainImageFile, userId);
                if (!imageUpload.Success)
                {
                    ModelState.AddModelError(nameof(vm.MainImageFile), imageUpload.Response);
                }
            }

            if (!ModelState.IsValid)
            {
                return View("UpdateCrowdfund", vm);
            }

            app.Name = vm.AppName;
            app.Archived = vm.Archived;

            bool wasHtmlModified;
            var newSettings = new CrowdfundSettings
            {
                Title = vm.Title,
                Enabled = vm.Enabled,
                EnforceTargetAmount = vm.EnforceTargetAmount,
                StartDate = vm.StartDate?.ToUniversalTime(),
                TargetCurrency = vm.TargetCurrency,
                HtmlMetaTags= safe.RawMeta(vm.HtmlMetaTags, out wasHtmlModified),
                Description = vm.Description,
                EndDate = vm.EndDate?.ToUniversalTime(),
                TargetAmount = vm.TargetAmount,
                MainImageUrl = app.GetSettings<CrowdfundSettings>()?.MainImageUrl,
                NotificationUrl = vm.NotificationUrl,
                Tagline = vm.Tagline,
                PerksTemplate = vm.PerksTemplate,
                SoundsEnabled = vm.SoundsEnabled,
                AnimationsEnabled = vm.AnimationsEnabled,
                ResetEveryAmount = vm.ResetEveryAmount,
                ResetEvery = resetEvery,
                DisplayPerksValue = vm.DisplayPerksValue,
                DisplayPerksRanking = vm.DisplayPerksRanking,
                SortPerksByPopularity = vm.SortPerksByPopularity,
                Sounds = parsedSounds,
                AnimationColors = parsedAnimationColors,
                FormId = vm.FormId,
                TaxRateId = vm.TaxRateId
            };

            if (imageUpload?.Success is true)
            {
                newSettings.MainImageUrl = new UnresolvedUri.FileIdUri(imageUpload.StoredFile.Id);
            }
            else if (RemoveLogoFile)
            {
                newSettings.MainImageUrl = null;
                vm.MainImageUrl = null;
                vm.MainImageFile = null;
            }

            app.TagAllInvoices = vm.UseAllStoreInvoices;
            app.SetSettings(newSettings);

            await appService.UpdateOrCreateApp(app);

            eventAggregator.Publish(new UIAppsController.AppUpdated
            {
                AppId = appId,
                StoreId = app.StoreDataId,
                Settings = newSettings
            });
            if (wasHtmlModified)
            {
                TempData[WellKnownTempData.SuccessMessage] = StringLocalizer["Only meta tags are allowed in HTML headers. Your HTML code has been cleaned up accordingly."].Value;
            }
            else
            {
                TempData[WellKnownTempData.SuccessMessage] = StringLocalizer["App updated"].Value;
            }
            return RedirectToAction(nameof(UpdateCrowdfund), new { appId });
        }

        private async Task<string> GetStoreDefaultCurrentIfEmpty(string storeId, string currency)
        {
            if (string.IsNullOrWhiteSpace(currency))
            {
                var store = await storeRepository.FindStore(storeId);
                if (store == null)
                {
                    throw new Exception($"Could not find store with id {storeId}");
                }

                currency = store.GetStoreBlob().DefaultCurrency;
            }
            return currency.Trim().ToUpperInvariant();
        }

        private AppData GetCurrentApp() => HttpContext.GetAppDataOrNull();

        private string GetUserId() => User.GetIdOrNull();

        private async Task<bool> Throttle(CancellationToken cancellationToken) =>
            HttpContext.Connection is { RemoteIpAddress: { } addr } &&
            !await rateLimitService.Throttle(ZoneLimits.PublicInvoices, addr.ToString(), cancellationToken);

        private async Task<ViewCrowdfundViewModel> GetAppInfo(string appId)
        {
            var app1 = await appService.GetApp(appId, CrowdfundAppType.AppType, true);
            if (app1 is null)
            {
                return null;
            }
            var info = (ViewCrowdfundViewModel)await appType.GetInfo(app1);
            if (info is not null)
            {
                info.StoreBranding = await StoreBrandingViewModel.CreateAsync(Request, uriResolver, app1.StoreData.GetStoreBlob());
                info.HubPath = CrowdfundHub.GetHubPath(Request);
                info.SimpleDisplay = Request.Query.ContainsKey("simple");
            }
            return info;
        }
    }
}
