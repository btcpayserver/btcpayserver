using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Constants;
using BTCPayServer.Abstractions.Contracts;
using BTCPayServer.Abstractions.Extensions;
using BTCPayServer.Abstractions.Models;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using BTCPayServer.Data;
using BTCPayServer.Payments;
using BTCPayServer.Security;
using BTCPayServer.Services;
using BTCPayServer.Services.Rates;
using BTCPayServer.Services.Stores;
using BTCPayServer.Storage.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using StoreData = BTCPayServer.Data.StoreData;

namespace BTCPayServer.Controllers.Greenfield
{
    [ApiController]
    [Authorize(AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
    [EnableCors(CorsPolicies.All)]
    public class GreenfieldStoresController : ControllerBase
    {
        private readonly StoreRepository _storeRepository;
        private readonly CurrencyNameTable _currencyNameTable;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly FileService _fileService;
        private readonly UriResolver _uriResolver;
        private readonly JsonSerializerSettings _serializedSettings;
        private readonly PoliciesSettings _policiesSettings;
        private readonly IAuthorizationService _authorizationService;

        public GreenfieldStoresController(
            StoreRepository storeRepository,
            CurrencyNameTable currencyNameTable,
            UserManager<ApplicationUser> userManager,
            FileService fileService,
            IOptions<MvcNewtonsoftJsonOptions> jsonOptions,
            UriResolver uriResolver,
            PoliciesSettings policiesSettings,
            IAuthorizationService authorizationService)
        {
            _storeRepository = storeRepository;
            _currencyNameTable = currencyNameTable;
            _userManager = userManager;
            _fileService = fileService;
            _uriResolver = uriResolver;
            _serializedSettings = jsonOptions.Value.SerializerSettings;
            _policiesSettings = policiesSettings;
            _authorizationService = authorizationService;
        }

        [Authorize(Policy = Policies.CanViewStoreSettings, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpGet("~/api/v1/stores")]
        public async Task<ActionResult<IEnumerable<Client.Models.StoreData>>> GetStores()
        {
            var storesData = HttpContext.GetStoresData();
            var stores = new List<Client.Models.StoreData>();
            foreach (var storeData in storesData)
            {
                stores.Add(await FromModel(storeData));
            }
            return Ok(stores);
        }

        [Authorize(Policy = Policies.CanViewStoreSettings, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpGet("~/api/v1/stores/{storeId}")]
        public async Task<IActionResult> GetStore(string storeId)
        => Ok(await FromModel(HttpContext.GetStoreData()));

        [Authorize(Policy = Policies.CanModifyStoreSettings, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpDelete("~/api/v1/stores/{storeId}")]
        public async Task<IActionResult> RemoveStore(string storeId)
        {
            await _storeRepository.RemoveStore(storeId, User.GetId());
            return Ok();
        }

        [HttpPost("~/api/v1/stores")]
        [Authorize(Policy = Policies.CanModifyStoreSettingsUnscoped, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public async Task<IActionResult> CreateStore(CreateStoreRequest request)
        {
            var store = await _storeRepository.GetDefaultStoreTemplate();
            var template = await FromModel(store);
            request = MergeStoreRequestWithTemplate(request, template);
            var validationResult = Validate(request, template);
            if (validationResult != null) return validationResult;
            ToModel(request, store);

            var result = await _storeRepository.CreateStore(User.GetId(), store);
            if (result == StoreRepository.CreateStoreResult.QuotaExceeded)
            {
                return this.CreateAPIError(403, "store-limit-reached",
                    $"You have reached the maximum number of stores allowed.");
            }
            return Ok(await FromModel(store));
        }

        private T MergeStoreRequestWithTemplate<T>(T request, Client.Models.StoreData template) where T: StoreBaseData
        {
            var serializer = JsonSerializer.Create(_serializedSettings);
            var requestRaw = JObject.FromObject(request, serializer);
            var templateRaw = JObject.FromObject(template, serializer);
            templateRaw.Merge(requestRaw,
                new()
                {
                    MergeNullValueHandling = MergeNullValueHandling.Ignore,
                    MergeArrayHandling = MergeArrayHandling.Replace
                });
            var result = templateRaw.ToObject<T>(serializer);
            result.PublicInvoiceExpiration = request.PublicInvoiceExpiration;
            result.Receipt.PublicReceiptExpiration = request.Receipt?.PublicReceiptExpiration;
            return result;
        }

        [Authorize(Policy = Policies.CanModifyStoreSettings, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpPut("~/api/v1/stores/{storeId}")]
        public async Task<IActionResult> UpdateStore(string storeId, UpdateStoreRequest request)
        {
            var store = HttpContext.GetStoreData();
            var template = await FromModel(store);
            request = MergeStoreRequestWithTemplate(request, template);
            var validationResult = Validate(request, template);
            if (validationResult != null) return validationResult;
            ToModel(request, store);
            await _storeRepository.UpdateStore(store);
            return Ok(await FromModel(store));
        }

        [Authorize(Policy = Policies.CanModifyStoreSettings, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpPost("~/api/v1/stores/{storeId}/logo")]
        public async Task<IActionResult> UploadStoreLogo(string storeId, IFormFile file)
        {
            var user = await _userManager.GetUserAsync(User);
            var store = HttpContext.GetStoreData();
            if (user == null)
                return this.CreateAPIError(400, "user-not-found", "The user was not found");

            UploadImageResultModel upload = null;
            if (file is null)
                ModelState.AddModelError(nameof(file), "Invalid file");
            else
            {
                upload = await _fileService.UploadImage(file, user.Id);
                if (!upload.Success)
                    ModelState.AddModelError(nameof(file), upload.Response);
            }
            if (!ModelState.IsValid)
                return this.CreateValidationError(ModelState);

            try
            {
                var storedFile = upload!.StoredFile!;
                var blob = store.GetStoreBlob();
                blob.LogoUrl = new UnresolvedUri.FileIdUri(storedFile.Id);
                store.SetStoreBlob(blob);
                await _storeRepository.UpdateStore(store);

                return Ok(await FromModel(store));
            }
            catch (Exception e)
            {
                return this.CreateAPIError(404, "file-upload-failed", e.Message);
            }
        }

        [Authorize(Policy = Policies.CanModifyStoreSettings, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpDelete("~/api/v1/stores/{storeId}/logo")]
        public async Task<IActionResult> DeleteStoreLogo(string storeId)
        {
            var store = HttpContext.GetStoreData();

            var blob = store.GetStoreBlob();
            var fileId = (blob.LogoUrl as UnresolvedUri.FileIdUri)?.FileId;
            if (!string.IsNullOrEmpty(fileId))
            {
                await _fileService.RemoveFile(fileId, User.GetId());
                blob.LogoUrl = null;
                store.SetStoreBlob(blob);
                await _storeRepository.UpdateStore(store);
            }
            return Ok();
        }

        internal async Task<Client.Models.StoreData> FromModel(StoreData data)
        {
            var storeBlob = data.GetStoreBlob();
            return new Client.Models.StoreData
            {
                Id = data.Id,
                Name = data.StoreName,
                Website = data.StoreWebsite,
                Archived = data.Archived,
                BrandColor = storeBlob.BrandColor,
                RefundBOLT11Expiration = storeBlob.RefundBOLT11Expiration,
                ApplyBrandColorToBackend = storeBlob.ApplyBrandColorToBackend,
                CssUrl = storeBlob.CssUrl == null ? null : await _uriResolver.Resolve(Request.GetAbsoluteRootUri(), storeBlob.CssUrl),
                LogoUrl = storeBlob.LogoUrl == null ? null : await _uriResolver.Resolve(Request.GetAbsoluteRootUri(), storeBlob.LogoUrl),
                PaymentSoundUrl = storeBlob.PaymentSoundUrl == null ? null : await _uriResolver.Resolve(Request.GetAbsoluteRootUri(), storeBlob.PaymentSoundUrl),
                SupportUrl = storeBlob.StoreSupportUrl,
                SpeedPolicy = data.SpeedPolicy,
                DefaultPaymentMethod = data.GetDefaultPaymentId()?.ToString(),
                //blob
                //we do not include DefaultCurrencyPairs,Spread, PreferredExchange, RateScripting, RateScript  in this model and instead opt to set it in stores/storeid/rates endpoints
                //we do not include ExcludedPaymentMethods in this model and instead opt to set it in stores/storeid/payment-methods endpoints
                //we do not include EmailSettings in this model and instead opt to set it in stores/storeid/email endpoints
                //we do not include PaymentMethodCriteria because moving the CurrencyValueJsonConverter to the Client csproj is hard and requires a refactor (#1571 & #1572)
                NetworkFeeMode = storeBlob.NetworkFeeMode,
                DefaultCurrency = storeBlob.DefaultCurrency,
                AdditionalTrackedRates = (storeBlob.AdditionalTrackedRates ?? []).ToList(),
                Receipt = InvoiceDataBase.ReceiptOptions.Merge(storeBlob.ReceiptOptions, null),
                LightningAmountInSatoshi = storeBlob.LightningAmountInSatoshi,
                LightningPrivateRouteHints = storeBlob.LightningPrivateRouteHints,
                OnChainWithLnInvoiceFallback = storeBlob.OnChainWithLnInvoiceFallback,
                AllowZeroAmountInvoices = storeBlob.AllowZeroAmountInvoices,
                RedirectAutomatically = storeBlob.RedirectAutomatically,
                LazyPaymentMethods = storeBlob.LazyPaymentMethods,
                ShowRecommendedFee = storeBlob.ShowRecommendedFee,
                RecommendedFeeBlockTarget = storeBlob.RecommendedFeeBlockTarget,
                MonitoringExpiration = storeBlob.MonitoringExpiration,
                InvoiceExpiration = storeBlob.InvoiceExpiration,
                PublicInvoiceExpiration = storeBlob.PublicInvoiceExpiration,
                DisplayExpirationTimer = storeBlob.DisplayExpirationTimer,
                HtmlTitle = storeBlob.HtmlTitle,
                AnyoneCanCreateInvoice = storeBlob.AnyoneCanInvoice,
                LightningDescriptionTemplate = storeBlob.LightningDescriptionTemplate,
                PaymentTolerance = storeBlob.PaymentTolerance,
                PayJoinEnabled = storeBlob.PayJoinEnabled,
                ShowPayInWalletButton = storeBlob.ShowPayInWalletButton,
                ShowStoreHeader = storeBlob.ShowStoreHeader,
                CelebratePayment = storeBlob.CelebratePayment,
                PlaySoundOnPayment = storeBlob.PlaySoundOnPayment,
                PaymentMethodCriteria = storeBlob.PaymentMethodCriteria?.Where(criteria => criteria.Value is not null).Select(criteria => new PaymentMethodCriteriaData
                {
                    Above = criteria.Above,
                    Amount = criteria.Value.Value,
                    CurrencyCode = criteria.Value.Currency,
                    PaymentMethodId = criteria.PaymentMethod.ToString()
                }).ToList() ?? new List<PaymentMethodCriteriaData>()
            };
        }

        [SuppressMessage("ReSharper", "PossibleInvalidOperationException")]
        private void ToModel(StoreBaseData restModel, StoreData model)
        {
            // Dereference on .Value is fine. Those values should be set by the template
            var blob = model.GetStoreBlob();
            model.StoreName = restModel.Name;
            model.StoreWebsite = restModel.Website;
            model.Archived = restModel.Archived.Value;
            model.SpeedPolicy = restModel.SpeedPolicy.Value;
            PaymentMethodId.TryParse(restModel.DefaultPaymentMethod, out var defaultPaymentMethod);
            model.SetDefaultPaymentId(defaultPaymentMethod);
            //we do not include the default payment method in this model and instead opt to set it in the stores/storeid/payment-methods endpoints
            //blob
            //we do not include DefaultCurrencyPairs;Spread; PreferredExchange; RateScripting; RateScript  in this model and instead opt to set it in stores/storeid/rates endpoints
            //we do not include ExcludedPaymentMethods in this model and instead opt to set it in stores/storeid/payment-methods endpoints
            //we do not include EmailSettings in this model and instead opt to set it in stores/storeid/email endpoints
            //we do not include OnChainMinValue and LightningMaxValue because moving the CurrencyValueJsonConverter to the Client csproj is hard and requires a refactor (#1571 & #1572)
            blob.NetworkFeeMode = restModel.NetworkFeeMode.Value;
            blob.DefaultCurrency = restModel.DefaultCurrency;
            blob.AdditionalTrackedRates = restModel.AdditionalTrackedRates?.ToArray();
            blob.PublicInvoiceExpiration = restModel.PublicInvoiceExpiration;
            blob.ReceiptOptions = InvoiceDataBase.ReceiptOptions.Merge(restModel.Receipt, null);
            blob.LightningAmountInSatoshi = restModel.LightningAmountInSatoshi.Value;
            blob.LightningPrivateRouteHints = restModel.LightningPrivateRouteHints.Value;
            blob.OnChainWithLnInvoiceFallback = restModel.OnChainWithLnInvoiceFallback.Value;
            blob.AllowZeroAmountInvoices = restModel.AllowZeroAmountInvoices.Value;
            blob.LazyPaymentMethods = restModel.LazyPaymentMethods.Value;
            blob.RedirectAutomatically = restModel.RedirectAutomatically.Value;
            blob.ShowRecommendedFee = restModel.ShowRecommendedFee.Value;
            blob.RecommendedFeeBlockTarget = restModel.RecommendedFeeBlockTarget.Value;
            blob.StoreSupportUrl = restModel.SupportUrl;
            blob.MonitoringExpiration = restModel.MonitoringExpiration.Value;
            blob.InvoiceExpiration = restModel.InvoiceExpiration.Value;
            blob.DisplayExpirationTimer = restModel.DisplayExpirationTimer.Value;
            blob.HtmlTitle = restModel.HtmlTitle;
            blob.AnyoneCanInvoice = restModel.AnyoneCanCreateInvoice.Value;
            blob.LightningDescriptionTemplate = restModel.LightningDescriptionTemplate;
            blob.PaymentTolerance = restModel.PaymentTolerance.Value;
            blob.PayJoinEnabled = restModel.PayJoinEnabled.Value;
            blob.BrandColor = restModel.BrandColor;
            blob.ApplyBrandColorToBackend = restModel.ApplyBrandColorToBackend.Value;
            blob.LogoUrl = restModel.LogoUrl is null ? null : UnresolvedUri.Create(restModel.LogoUrl);
            blob.CssUrl = restModel.CssUrl is null ? null : UnresolvedUri.Create(restModel.CssUrl);
            blob.RefundBOLT11Expiration = restModel.RefundBOLT11Expiration.Value;
            blob.PaymentSoundUrl = restModel.PaymentSoundUrl is null ? null : UnresolvedUri.Create(restModel.PaymentSoundUrl);
            if (restModel.ShowPayInWalletButton.HasValue)
                blob.ShowPayInWalletButton = restModel.ShowPayInWalletButton.Value;
            if (restModel.ShowStoreHeader.HasValue)
                blob.ShowStoreHeader = restModel.ShowStoreHeader.Value;
            if (restModel.CelebratePayment.HasValue)
                blob.CelebratePayment = restModel.CelebratePayment.Value;
            if (restModel.PlaySoundOnPayment.HasValue)
                blob.PlaySoundOnPayment = restModel.PlaySoundOnPayment.Value;
            blob.PaymentMethodCriteria = restModel.PaymentMethodCriteria?.Select(criteria =>
                new PaymentMethodCriteria
                {
                    Above = criteria.Above,
                    Value = new CurrencyValue
                    {
                        Currency = criteria.CurrencyCode,
                        Value = criteria.Amount
                    },
                    PaymentMethod = PaymentMethodId.Parse(criteria.PaymentMethodId)
                }).ToList() ?? new List<PaymentMethodCriteria>();
            model.SetStoreBlob(blob);
        }

        private IActionResult Validate(StoreBaseData request, StoreBaseData existing)
        {
            if (request is null)
            {
                return BadRequest();
            }

            if (request.AdditionalTrackedRates?.Count > 100)
                request.AddModelError(r => r.AdditionalTrackedRates, "At most 100 tracked currencies are allowed.", this);
            else if (request.AdditionalTrackedRates?.Any(rate => rate?.Length > 16) is true)
                request.AddModelError(r => r.AdditionalTrackedRates, "Currency codes must not exceed 16 characters.", this);

            if (!string.IsNullOrEmpty(request.DefaultPaymentMethod) &&
                !PaymentMethodId.TryParse(request.DefaultPaymentMethod, out _))
            {
                ModelState.AddModelError(nameof(request.Name), "DefaultPaymentMethod is invalid");
            }
            if (request.RefundBOLT11Expiration < TimeSpan.FromDays(0) ||
                request.RefundBOLT11Expiration > TimeSpan.FromDays(365 * 10))
                ModelState.AddModelError(nameof(request.RefundBOLT11Expiration), "refundBOLT11Expiration should be between 0 and 3650 days");
            if (request.PublicInvoiceExpiration < TimeSpan.Zero ||
                request.PublicInvoiceExpiration > TimeSpan.FromDays(LengthLimits.MaxExpirationDays))
                request.AddModelError(r => r.PublicInvoiceExpiration,
                    $"PublicInvoiceExpiration must be between 0 and {LengthLimits.MaxExpirationDays} days", this);
            if (request.Receipt?.PublicReceiptExpiration < TimeSpan.Zero ||
                request.Receipt?.PublicReceiptExpiration > TimeSpan.FromDays(LengthLimits.MaxExpirationDays))
                request.AddModelError(r => r.Receipt.PublicReceiptExpiration,
                    $"PublicReceiptExpiration must be between 0 and {LengthLimits.MaxExpirationDays} days", this);

            if (string.IsNullOrEmpty(request.Name))
                ModelState.AddModelError(nameof(request.Name), "Name is missing");
            else if (request.Name.Length < 1 || request.Name.Length > 50)
                ModelState.AddModelError(nameof(request.Name), "Name can only be between 1 and 50 characters");
            if (!string.IsNullOrEmpty(request.Website) &&
                ((request.Website != existing.Website && request.Website.Length > 500) ||
                 !Uri.TryCreate(request.Website, UriKind.Absolute, out var websiteUri) || websiteUri.Scheme is not ("http" or "https")))
            {
                ModelState.AddModelError(nameof(request.Website), "Website is not a valid url");
            }
            if (!string.IsNullOrEmpty(request.LogoUrl) &&
                ((request.LogoUrl != existing.LogoUrl && request.LogoUrl.Length > LengthLimits.MaxUrlLength) ||
                 !Uri.TryCreate(request.LogoUrl, UriKind.Absolute, out _)))
            {
                ModelState.AddModelError(nameof(request.LogoUrl), "Logo is not a valid url");
            }
            if (!string.IsNullOrEmpty(request.CssUrl) &&
                ((request.CssUrl != existing.CssUrl && request.CssUrl.Length > 500) ||
                 !Uri.TryCreate(request.CssUrl, UriKind.Absolute, out var cssUri) || cssUri.Scheme is not ("http" or "https" or "fileid")))
            {
                ModelState.AddModelError(nameof(request.CssUrl), "CSS is not a valid url");
            }
            if (!string.IsNullOrEmpty(request.BrandColor) && !ColorPalette.IsValid(request.BrandColor))
            {
                ModelState.AddModelError(nameof(request.BrandColor), "Brand color is not a valid HEX Color (e.g. #F7931A)");
            }
            if (!string.IsNullOrEmpty(request.SupportUrl) &&
                (!Uri.TryCreate(request.SupportUrl, UriKind.Absolute, out var supportUri) || supportUri.Scheme is not ("http" or "https" or "mailto")))
            {
                ModelState.AddModelError(nameof(request.SupportUrl), "Support URL is not a valid url");
            }
            if (request.InvoiceExpiration < TimeSpan.FromMinutes(1) || request.InvoiceExpiration > TimeSpan.FromMinutes(60 * 24 * 24))
                ModelState.AddModelError(nameof(request.InvoiceExpiration), "InvoiceExpiration can only be between 1 and 34560 mins");
            if (request.DisplayExpirationTimer < TimeSpan.FromMinutes(1) || request.DisplayExpirationTimer > TimeSpan.FromMinutes(60 * 24 * 24))
                ModelState.AddModelError(nameof(request.DisplayExpirationTimer), "DisplayExpirationTimer can only be between 1 and 34560 mins");
            if (request.MonitoringExpiration < TimeSpan.FromMinutes(10) || request.MonitoringExpiration > TimeSpan.FromMinutes(60 * 24 * 24))
                ModelState.AddModelError(nameof(request.MonitoringExpiration), "MonitoringExpiration can only be between 10 and 34560 mins");
            if (request.PaymentTolerance < 0 || request.PaymentTolerance > 100)
                ModelState.AddModelError(nameof(request.PaymentTolerance), "PaymentTolerance can only be between 0 and 100 percent");

            if (request.PaymentMethodCriteria?.Any() is true)
            {
                for (int index = 0; index < request.PaymentMethodCriteria.Count; index++)
                {
                    var i = index;
                    PaymentMethodCriteriaData pmc = request.PaymentMethodCriteria[index];
                    if (string.IsNullOrEmpty(pmc.CurrencyCode))
                    {
                        request.AddModelError(data => data.PaymentMethodCriteria[i].CurrencyCode, "CurrencyCode is required", this);
                    }
                    else if (_currencyNameTable.GetCurrencyData(pmc.CurrencyCode, false) is null)
                    {
                        request.AddModelError(data => data.PaymentMethodCriteria[i].CurrencyCode, "CurrencyCode is invalid", this);
                    }

                    if (string.IsNullOrEmpty(pmc.PaymentMethodId) || PaymentMethodId.TryParse(pmc.PaymentMethodId) is null)
                    {
                        request.AddModelError(data => data.PaymentMethodCriteria[i].PaymentMethodId, "Payment method was invalid", this);
                    }

                    if (pmc.Amount < 0)
                    {
                        request.AddModelError(data => data.PaymentMethodCriteria[i].Amount, "Amount must be greater than 0", this);
                    }
                }
            }
            return !ModelState.IsValid ? this.CreateValidationError(ModelState) : null;
        }
    }
}
