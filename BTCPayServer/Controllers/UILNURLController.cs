using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Constants;
using BTCPayServer.Abstractions.Contracts;
using BTCPayServer.Abstractions.Extensions;
using BTCPayServer.Abstractions.Models;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using BTCPayServer.Controllers;
using BTCPayServer.Data;
using BTCPayServer.Data.Payouts.LightningLike;
using BTCPayServer.Events;
using BTCPayServer.HostedServices;
using BTCPayServer.Lightning;
using BTCPayServer.Logging;
using BTCPayServer.Payments;
using BTCPayServer.Payments.Lightning;
using BTCPayServer.Payments.LNURLPay;
using BTCPayServer.PayoutProcessors;
using BTCPayServer.PayoutProcessors.Lightning;
using BTCPayServer.Payouts;
using BTCPayServer.Plugins;
using BTCPayServer.Plugins.Crowdfund;
using BTCPayServer.Plugins.Crowdfund.Models;
using BTCPayServer.Plugins.PointOfSale;
using BTCPayServer.Services;
using BTCPayServer.Services.Apps;
using BTCPayServer.Services.Invoices;
using BTCPayServer.Services.Rates;
using BTCPayServer.Services.Stores;
using LNURL;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using NBitcoin;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NicolasDorier.RateLimits;
using LightningAddressData = BTCPayServer.Data.LightningAddressData;

namespace BTCPayServer
{
    [Route("~/{cryptoCode}/[controller]/")]
    [Route("~/{cryptoCode}/lnurl/")]
    public class UILNURLController : Controller
    {
        private readonly InvoiceRepository _invoiceRepository;
        private readonly EventAggregator _eventAggregator;
        private readonly PayoutMethodHandlerDictionary _payoutHandlers;
        private readonly StoreRepository _storeRepository;
        private readonly AppService _appService;
        private readonly UIInvoiceController _invoiceController;
        private readonly LinkGenerator _linkGenerator;
        private readonly LightningAddressService _lightningAddressService;
        private readonly PullPaymentHostedService _pullPaymentHostedService;
        private readonly IPluginHookService _pluginHookService;
        private readonly InvoiceActivator _invoiceActivator;
        private readonly PaymentMethodHandlerDictionary _handlers;
        private readonly PayoutProcessorService _payoutProcessorService;
        private readonly CurrencyNameTable _currencies;
        private readonly DisplayFormatter _displayFormatter;
        private readonly IRateLimitService _rateLimitService;
        public Logs Logs { get; }
        public IStringLocalizer StringLocalizer { get; }

        public UILNURLController(InvoiceRepository invoiceRepository,
            EventAggregator eventAggregator,
            PayoutMethodHandlerDictionary payoutHandlers,
            PaymentMethodHandlerDictionary handlers,
            PayoutProcessorService payoutProcessorService,
            StoreRepository storeRepository,
            AppService appService,
            UIInvoiceController invoiceController,
            LinkGenerator linkGenerator,
            LightningAddressService lightningAddressService,
            PullPaymentHostedService pullPaymentHostedService,
            IPluginHookService pluginHookService,
            IStringLocalizer stringLocalizer,
            InvoiceActivator invoiceActivator,
            CurrencyNameTable currencies, DisplayFormatter displayFormatter,
            IRateLimitService rateLimitService,
            Logs logs)
        {
            Logs = logs;
            _currencies = currencies;
            _displayFormatter = displayFormatter;
            _rateLimitService = rateLimitService;
            _invoiceRepository = invoiceRepository;
            _eventAggregator = eventAggregator;
            _payoutHandlers = payoutHandlers;
            _handlers = handlers;
            _payoutProcessorService = payoutProcessorService;
            _storeRepository = storeRepository;
            _appService = appService;
            _invoiceController = invoiceController;
            _linkGenerator = linkGenerator;
            _lightningAddressService = lightningAddressService;
            _pullPaymentHostedService = pullPaymentHostedService;
            _pluginHookService = pluginHookService;
            _invoiceActivator = invoiceActivator;
            StringLocalizer = stringLocalizer;
        }

        [EnableCors(CorsPolicies.All)]
        [HttpGet("withdraw/pp/{pullPaymentId}")]
        public Task<IActionResult> GetLNURLForPullPayment(string cryptoCode, string pullPaymentId, [FromQuery] string pr, CancellationToken cancellationToken)
        {
            return GetLNURLForPullPayment(cryptoCode, pullPaymentId, pr, pullPaymentId, false, cancellationToken);
        }

        [NonAction]
        internal async Task<IActionResult> GetLNURLForPullPayment(string cryptoCode, string pullPaymentId, string pr, string k1, bool nonInteractiveOnly, CancellationToken cancellationToken)
        {
            var network = GetNetwork(cryptoCode);
            if (network is null || !network.SupportLightning)
            {
                return NotFound();
            }

            var pmi = PayoutTypes.LN.GetPayoutMethodId(cryptoCode);
            var paymentMethodId = PaymentTypes.LN.GetPaymentMethodId(cryptoCode);
            var pp = await _pullPaymentHostedService.GetPullPayment(pullPaymentId, true);
            if (pp is null || !pp.IsRunning() || !pp.IsSupported(pmi) || !_payoutHandlers.TryGetValue(pmi, out var payoutHandler))
            {
                return NotFound();
            }

            var blob = pp.GetBlob();
            if (!_pullPaymentHostedService.SupportsLNURL(pp, blob))
            {
                return NotFound();
            }

            var unit = pp.Currency == "SATS" ? LightMoneyUnit.Satoshi : LightMoneyUnit.BTC;
            var progress = _pullPaymentHostedService.CalculatePullPaymentProgress(pp, DateTimeOffset.UtcNow);
            var remaining = progress.Limit - progress.Completed - progress.Awaiting;
            var request = new LNURLWithdrawRequest
            {
                MaxWithdrawable = LightMoney.FromUnit(remaining, unit),
                K1 = k1,
                BalanceCheck = new Uri(Request.GetCurrentUrl()),
                CurrentBalance = LightMoney.FromUnit(remaining, unit),
                MinWithdrawable =
                    LightMoney.FromUnit(
                        Math.Min(await payoutHandler.GetMinimumPayoutAmount(null), remaining),
                        unit),
                Tag = "withdrawRequest",
                Callback = new Uri(Request.GetCurrentUrl()),
                // It's not `pp.GetBlob().Description` because this would be HTML
                // and LNUrl UI's doesn't expect HTML there
                DefaultDescription = pp.GetBlob().Name ?? string.Empty,
            };
            if (pr is null)
            {
                return Ok(request);
            }

            if (!BOLT11PaymentRequest.TryParse(pr, out var result, network.NBitcoinNetwork) || result is null)
            {
                return BadRequest(new LNUrlStatusResponse { Status = "ERROR", Reason = "Payment request was not a valid BOLT11" });
            }

            if (result.MinimumAmount < request.MinWithdrawable || result.MinimumAmount > request.MaxWithdrawable)
                return BadRequest(new LNUrlStatusResponse { Status = "ERROR", Reason = $"Payment request was not within bounds ({request.MinWithdrawable.ToUnit(LightMoneyUnit.Satoshi)} - {request.MaxWithdrawable.ToUnit(LightMoneyUnit.Satoshi)} sats)" });

            var store = await _storeRepository.FindStore(pp.StoreId);
            var pm = store!.GetPaymentMethodConfig<LightningPaymentMethodConfig>(paymentMethodId, _handlers);
            if (pm is null)
            {
                return NotFound();
            }

            var processors = await _payoutProcessorService.GetProcessors(new PayoutProcessorService.PayoutProcessorQuery()
            {
                Stores = [pp.StoreId],
                PayoutMethods = [pmi],
                Processors = [LightningAutomatedPayoutSenderFactory.ProcessorName]
            });
            var processorBlob = processors.FirstOrDefault()?.HasTypedBlob<LightningAutomatedPayoutBlob>().GetBlob();
			var instantProcessing = processorBlob?.ProcessNewPayoutsInstantly is true;
            if (nonInteractiveOnly && !instantProcessing)
            {
                return BadRequest(new LNUrlStatusResponse { Status = "ERROR", Reason = "Payment cancelled: The payer must activate the lightning automated payment process and must check \"Process approved payouts instantly\"." });
            }

			var interval = processorBlob?.Interval.TotalMinutes;
			var autoApprove = pp.GetBlob().AutoApproveClaims;
            if (nonInteractiveOnly && !autoApprove)
            {
                return BadRequest(new LNUrlStatusResponse { Status = "ERROR", Reason = "Payment cancelled: The payer must activate \"Automatically approve claims\" in the settings of the pull payment." });
            }

			var claimResponse = await _pullPaymentHostedService.Claim(new ClaimRequest
            {
                Destination = new BoltInvoiceClaimDestination(pr, result),
                PayoutMethodId = pmi,
                PullPaymentId = pullPaymentId,
                StoreId = pp.StoreId,
                NonInteractiveOnly = nonInteractiveOnly,
                ClaimedAmount = result.MinimumAmount.ToDecimal(unit),
            });

            if (claimResponse.Result != ClaimRequest.ClaimResult.Ok)
                return BadRequest(new LNUrlStatusResponse { Status = "ERROR", Reason = $"Payment request could not be paid (Claim result: {claimResponse.Result})" });
            var payout = claimResponse.PayoutData;
			DateTimeOffset since = DateTimeOffset.UtcNow;
            while (true)
            {
                switch (payout.State)
                {
                    case PayoutState.Completed:
                        return Ok(new LNUrlStatusResponse { Status = "OK" });
                    case PayoutState.Cancelled:
                        return BadRequest(new LNUrlStatusResponse { Status = "ERROR", Reason = "Payment request could not be paid (Payout state: Cancelled)" });
					case PayoutState.AwaitingApproval when !autoApprove:
						return Ok(new LNUrlStatusResponse
						{
							Status = "OK",
							Reason =
								"The request has been recorded, but still need to be approved before execution."
						});
				}
				if (instantProcessing)
				{
					if (DateTimeOffset.UtcNow - since > TimeSpan.FromSeconds(10.0))
						return Ok(new LNUrlStatusResponse
						{
							Status = "OK",
							Reason = $"The payment is in pending state and should be completed shortly. ({payout.State})"
						});
					await WaitPayoutChanged(claimResponse.PayoutData.Id, cancellationToken);
					payout = (await _pullPaymentHostedService.GetPayouts(new PullPaymentHostedService.PayoutQuery()
					{
						PayoutIds = [claimResponse.PayoutData.Id]
					})).Single();
				}
				else
				{
					var message = interval switch
					{
						double intervalMinutes => $"The payment will be sent after {intervalMinutes} minutes.",
						null => "The sender needs to send the payment manually. (Or activate the lightning automated payment processor)"
					};
					return Ok(new LNUrlStatusResponse
					{
						Status = "OK",
						Reason = $"The request has been approved. {message}"
					});
				}
            }
        }

        private async Task WaitPayoutChanged(string payoutId, CancellationToken cancellationToken)
        {
            using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            // We also wait delay, in case we missed the event
            var delay = Task.Delay(1000, cts.Token);
            var payoutEvent = _eventAggregator.WaitNext<PayoutEvent>(o => o.Payout.Id == payoutId, cts.Token);
            await Task.WhenAny(delay, payoutEvent);
            cts.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
        }

        private BTCPayNetwork GetNetwork(string cryptoCode)
        {
            if (!_handlers.TryGetValue(PaymentTypes.LNURL.GetPaymentMethodId(cryptoCode), out var o) ||
                o is not LNURLPayPaymentHandler { Network: var network })
                return null;
            return network;
        }

        [HttpGet("pay/app/{appId}/{itemCode?}")]
        public async Task<IActionResult> GetLNURLForApp(string cryptoCode, string appId, string itemCode = null)
        {
            var network = GetNetwork(cryptoCode);
            var app = await _appService.GetApp(appId, null, true);
            var store = app?.StoreData;
            if (store is null)
                return NotFound();
            if (network?.SupportLightning is not true ||
                GetLNUrlPaymentMethodId(cryptoCode, store, out _) is null)
                return NotFound(StringLocalizer["LNURL or LN is disabled"]);

            AppItem[] items;
            string currencyCode;
            PointOfSaleSettings posS = null;
            switch (app.AppType)
            {
                case CrowdfundAppType.AppType:
                    var cfS = app.GetSettings<CrowdfundSettings>();
                    if (!cfS.Enabled ||
                        (cfS.StartDate.HasValue && DateTime.UtcNow < cfS.StartDate) ||
                        (cfS.EndDate.HasValue && DateTime.UtcNow > cfS.EndDate))
                        return NotFound("Crowdfund is not currently active");
                    if (cfS.EnforceTargetAmount &&
                        await _appService.GetAppType(app.AppType).GetInfo(app) is ViewCrowdfundViewModel info &&
                        info.Info.PendingProgressPercentage.GetValueOrDefault(0) +
                        info.Info.ProgressPercentage.GetValueOrDefault(0) >= 100)
                        return NotFound("Crowdfund is not currently active");
                    currencyCode = cfS.TargetCurrency;
                    items = AppService.Parse(cfS.PerksTemplate, false);
                    break;
                case PointOfSaleAppType.AppType:
                    posS = app.GetSettings<PointOfSaleSettings>();
                    if (!string.IsNullOrEmpty(posS.FormId))
                        return NotFound();
                    currencyCode = posS.Currency;
                    items = AppService.Parse(posS.Template, false);
                    break;
                default:
                    //TODO: Allow other apps to define lnurl support
                    return NotFound();
            }

            AppItem item = null;
            if (!string.IsNullOrEmpty(itemCode))
            {
                var escapedItemId = Extensions.UnescapeBackSlashUriString(itemCode);
                item = items.FirstOrDefault(item1 =>
                    item1.Id.Equals(itemCode, StringComparison.InvariantCultureIgnoreCase) ||
                    item1.Id.Equals(escapedItemId, StringComparison.InvariantCultureIgnoreCase));

                if (item is null || item.Inventory <= 0)
                    return NotFound();
            }
            else if (app.AppType == PointOfSaleAppType.AppType && posS?.ShowCustomAmount is not true)
            {
                return NotFound();
            }

            var order = new PoSOrder(_currencies.GetNumberFormatInfo(currencyCode, true).CurrencyDecimalDigits);

            var posAppData = new PosAppData();
            posAppData.Cart = [];
            if (item != null)
            {
                posAppData.Cart = new PosAppCartItem[] { new() { Id = item.Id, Count = 1, Price = item.Price ?? 0 } };
                order.AddLine(new(item.Id ?? "", 1, item.Price ?? 0m, item.TaxRate ?? posS?.DefaultTaxRate ?? 0m));
            }

            var isTopup = item is null or { PriceType: AppItemPriceType.Topup } or { Price: null };
            var summary = isTopup ? new PoSOrder.OrderSummary() : order.Calculate();
            var receiptData = PosReceiptData.Create(isTopup, item is {} ? new[]{ item } : [], posAppData, order, summary, currencyCode, _displayFormatter);
            var createInvoice = new CreateInvoiceRequest
            {
                Amount =  isTopup ? null : summary.PriceTaxIncludedWithTips,
                Currency = currencyCode,
                Checkout = new InvoiceDataBase.CheckoutOptions
                {
                    RedirectURL = app.AppType switch
                    {
                        PointOfSaleAppType.AppType => app.GetSettings<PointOfSaleSettings>().RedirectUrl ??
                                                       HttpContext.Request.GetAbsoluteUri($"/apps/{app.Id}/pos"),
                        _ => null
                    }
                },
                Metadata = new InvoiceMetadata
                {
                    ItemCode = item?.Id,
                    ItemDesc = item?.Title,
                    TaxIncluded = summary.Tax == 0m ? null : summary.Tax,
                    OrderId = AppService.GetRandomOrderId(),
                    OrderUrl = Request.GetDisplayUrl(),
                    PosData = JObject.FromObject(posAppData),
                    ReceiptData = receiptData
                }.ToJObject(),
                AdditionalSearchTerms = new[] { AppService.GetAppSearchTerm(app) }
            };

            var allowOverpay = item?.PriceType is not AppItemPriceType.Fixed;

            return await GetLNURLRequest(
                cryptoCode,
                store,
                store.GetStoreBlob(),
                createInvoice,
                additionalTags: new List<string> { AppService.GetAppInternalTag(appId) },
                allowOverpay: allowOverpay);
        }

        public class EditLightningAddressVM
        {
            public class EditLightningAddressItem : LightningAddressSettings.LightningAddressItem
            {
                [Required]
                [RegularExpression("[a-zA-Z0-9-_]+")]
                public string Username { get; set; }
            }

            public EditLightningAddressItem Add { get; set; }
            public List<EditLightningAddressItem> Items { get; set; } = new();
        }

        public class LightningAddressSettings
        {
            public class LightningAddressItem
            {
                public string StoreId { get; set; }
                [Display(Name = "Invoice currency")] public string CurrencyCode { get; set; }

                [Display(Name = "Min sats")]
                [Range(1, double.PositiveInfinity)]
                public decimal? Min { get; set; }

                [Display(Name = "Max sats")]
                [Range(1, double.PositiveInfinity)]
                public decimal? Max { get; set; }

                [Display(Name = "Invoice metadata")]
                public string InvoiceMetadata { get; set; }
            }

            public ConcurrentDictionary<string, LightningAddressItem> Items { get; } = new();
            public ConcurrentDictionary<string, string[]> StoreToItemMap { get; } = new();
        }

        [HttpGet("~/.well-known/lnurlp/{username}")]
        [EnableCors(CorsPolicies.All)]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> ResolveLightningAddress(string username)
        {
            if (string.IsNullOrEmpty(username))
                return NotFound("Unknown username");

            LNURLPayRequest lnurlRequest;

            // Check core and fall back to lookup Lightning Address via plugins
            var lightningAddressSettings = await _lightningAddressService.ResolveByAddress(username);
            if (lightningAddressSettings is null)
            {
                var resolver = (LightningAddressResolver)await _pluginHookService.ApplyFilter("resolve-lnurlp-request-for-lightning-address",
                    new LightningAddressResolver(username));

                lnurlRequest = resolver.LNURLPayRequest;
                if (lnurlRequest is null)
                    return NotFound("Unknown username");
            }
            else
            {
                var store = await _storeRepository.FindStore(lightningAddressSettings.StoreDataId);
                if (store is null)
                    return NotFound("Unknown username");

                var cryptoCode = "BTC";
                if (GetLNUrlPaymentMethodId(cryptoCode, store, out var lnUrlMethod) is null)
                    return NotFound("LNURL not available for store");

                var blob = lightningAddressSettings.GetBlob();
                lnurlRequest = new StoreLNURLPayRequest
                {
                    Tag = "payRequest",
                    MinSendable = blob?.Min is decimal min ? new LightMoney(min, LightMoneyUnit.Satoshi) : null,
                    MaxSendable = blob?.Max is decimal max ? new LightMoney(max, LightMoneyUnit.Satoshi) : null,
                    CommentAllowed = lnUrlMethod.LUD12Enabled ? 2000 : 0,
                    Store = store
                };

                var lnUrlMetadata = new Dictionary<string, string>
                {
                    ["text/identifier"] = $"{username}@{Request.Host}"
                };
                SetLNUrlDescriptionMetadata(lnUrlMetadata, store, store.GetStoreBlob(), null);
                lnurlRequest.Metadata =
                    JsonConvert.SerializeObject(lnUrlMetadata.Select(kv => new[] { kv.Key, kv.Value }));

                lnurlRequest.Callback = new Uri(_linkGenerator.GetUriByAction(
                    action: nameof(GetLNURLForLightningAddress),
                    controller: "UILNURL",
                    values: new { cryptoCode, username }, Request.Scheme, Request.Host, Request.PathBase));
            }

            NormalizeSendable(lnurlRequest);
            lnurlRequest = await _pluginHookService.ApplyFilter("modify-lnurlp-request", lnurlRequest) as LNURLPayRequest;
            return Ok(lnurlRequest);
        }

        /// <summary>
        /// LUD-21: Verify payment status for an LNURL payment.
        /// Returns settlement status and preimage for a given payment hash.
        /// </summary>
        [HttpGet("~/lnurlp/verify/{paymentHash}")]
        [EnableCors(CorsPolicies.All)]
        public async Task<IActionResult> LnurlPayVerify(string paymentHash)
        {
            if (string.IsNullOrEmpty(paymentHash))
                return NotFound();

            // A Lightning payment hash is exactly 32 bytes / 64 hex chars.
            // Reject anything else up front to avoid pointless DB lookups on garbage input.
            if (paymentHash.Length != 64 || !paymentHash.All(Uri.IsHexDigit))
                return NotFound(new LNUrlStatusResponse { Status = "ERROR", Reason = "Not found" });

            paymentHash = paymentHash.ToLowerInvariant();

            var cryptoCode = "BTC";
            var pmi = PaymentTypes.LNURL.GetPaymentMethodId(cryptoCode);

            // Find invoice by payment hash via AddressInvoices index
            var invoice = await _invoiceRepository.GetInvoiceFromAddress(pmi, paymentHash);
            if (invoice is null)
                return NotFound(new LNUrlStatusResponse { Status = "ERROR", Reason = "Not found" });

            var store = await _storeRepository.FindStore(invoice.StoreId);
            if (store is null)
                return NotFound(new LNUrlStatusResponse { Status = "ERROR", Reason = "Not found" });

            var lnUrlPmi = GetLNUrlPaymentMethodId(cryptoCode, store, out var lnUrlMethod);
            if (lnUrlPmi is null || !lnUrlMethod.LUD21Enabled)
                return NotFound(new LNUrlStatusResponse { Status = "ERROR", Reason = "Not found" });

            var prompt = invoice.GetPaymentPrompt(pmi);
            if (prompt is null)
                return NotFound(new LNUrlStatusResponse { Status = "ERROR", Reason = "Not found" });

            var handler = (LNURLPayPaymentHandler)_handlers[pmi];
            var details = handler.ParsePaymentPromptDetails(prompt.Details);

            if (!string.Equals(details.PaymentHash?.ToString(), paymentHash, StringComparison.Ordinal))
                return NotFound(new LNUrlStatusResponse { Status = "ERROR", Reason = "Not found" });

            var payment = invoice.GetPayments(true)
                .Where(p => p.PaymentMethodId == pmi && p.Status == PaymentStatus.Settled)
                .Select(p => handler.ParsePaymentDetails(p.Details))
                .FirstOrDefault(p => string.Equals(p.PaymentHash, paymentHash, StringComparison.Ordinal));
            var settled = payment is not null;
            var preimage = payment?.Preimage;

            return Ok(new
            {
                status = "OK",
                settled,
                preimage,
                pr = prompt.Destination
            });
        }

        [HttpGet("pay/lnaddress/{username}")]
        [EnableCors(CorsPolicies.All)]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> GetLNURLForLightningAddress(string cryptoCode, string username, [FromQuery] long? amount = null, string comment = null)
        {
            var lightningAddressSettings = await _lightningAddressService.ResolveByAddress(username);
            if (lightningAddressSettings is null)
                return NotFound(StringLocalizer["Unknown username"]);
            var blob = lightningAddressSettings.GetBlob();
            var store = await _storeRepository.FindStore(lightningAddressSettings.StoreDataId);
            if (store is null)
                return NotFound(StringLocalizer["Unknown username"]);

            var address = $"{username}@{Request.Host}";
            var invoiceMetadata = blob?.InvoiceMetadata ?? new();
            invoiceMetadata.TryAdd("lightningAddress", address);
            var result = await GetLNURLRequest(
               cryptoCode,
               store,
               store.GetStoreBlob(),
               new CreateInvoiceRequest
               {
                   Currency = blob?.CurrencyCode,
                   Metadata = blob?.InvoiceMetadata
               },
               new StoreLNURLPayRequest
               {
                   MinSendable = blob?.Min is decimal min ? new LightMoney(min, LightMoneyUnit.Satoshi) : null,
                   MaxSendable = blob?.Max is decimal max ? new LightMoney(max, LightMoneyUnit.Satoshi) : null,
                   Store = store,
               },
               new Dictionary<string, string>
               {
                   { "text/identifier", address }
               });
            if (result is not OkObjectResult ok || ok.Value is not LNURLPayRequest payRequest)
                return result;
            var invoiceId = payRequest.Callback.AbsoluteUri.Split('/').Last();
            return await GetLNURLForInvoice(invoiceId, cryptoCode, amount, comment);
        }


        [HttpGet("{storeId}/pay")]
        [EnableCors(CorsPolicies.All)]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> GetLNUrlForStore(
            string cryptoCode,
            string storeId,
            string currency = null,
            string orderId = null,
            decimal? amount = null)
        {
            var store = await _storeRepository.FindStore(storeId);
            if (store is null)
                return NotFound();

            var blob = store.GetStoreBlob();
            if (!blob.AnyoneCanInvoice)
                return NotFound(StringLocalizer["'Anyone can invoice' is turned off"]);
            if (amount is <= 0)
                return BadRequest(StringLocalizer["Please provide an amount greater than 0"]);
            var metadata = new InvoiceMetadata();
            if (!string.IsNullOrEmpty(orderId))
            {
                metadata.OrderId = orderId;
            }
            return await GetLNURLRequest(
                cryptoCode,
                store,
                blob,
                new CreateInvoiceRequest
                {
                    Amount = amount,
                    Metadata = metadata.ToJObject(),
                    Currency = currency
                });
        }

        [NonAction]
        public async Task<IActionResult> GetLNURLRequest(
            string cryptoCode,
            Data.StoreData store,
            Data.StoreBlob blob,
            CreateInvoiceRequest createInvoice,
            LNURLPayRequest lnurlRequest = null,
            Dictionary<string, string> lnUrlMetadata = null,
            List<string> additionalTags = null,
            bool allowOverpay = true)
        {
            var pmi = GetLNUrlPaymentMethodId(cryptoCode, store, out _);
            if (pmi is null)
                return NotFound(StringLocalizer["LNURL or LN is disabled"]);

            InvoiceEntity i;
            try
            {
                createInvoice.Checkout ??= new InvoiceDataBase.CheckoutOptions();
                createInvoice.Checkout.LazyPaymentMethods = false;
                createInvoice.Checkout.PaymentMethods = new[] { pmi.ToString() };
                i = await _invoiceController.CreateInvoiceCoreRaw(createInvoice, store, Request.GetAbsoluteRoot(), additionalTags);
            }
            catch (Exception e)
            {
                return this.CreateAPIError(null, e.Message);
            }
            lnurlRequest = await CreateLNUrlRequestFromInvoice(cryptoCode, i, store, blob, lnurlRequest, lnUrlMetadata, allowOverpay);
            return lnurlRequest is null
                ? BadRequest(new LNUrlStatusResponse { Status = "ERROR", Reason = "Unable to create LNURL request." })
                : Ok(lnurlRequest);
        }

        private async Task<LNURLPayRequest> CreateLNUrlRequestFromInvoice(
            string cryptoCode,
            InvoiceEntity i,
            Data.StoreData store,
            StoreBlob blob,
            LNURLPayRequest lnurlRequest = null,
            Dictionary<string, string> lnUrlMetadata = null,
            bool allowOverpay = true)
        {
            var pmi = GetLNUrlPaymentMethodId(cryptoCode, store, out var lnUrlMethod);
            if (pmi is null)
                return null;
            lnurlRequest ??= new StoreLNURLPayRequest{Store = store};
            lnUrlMetadata ??= new Dictionary<string, string>();

            var pm = i.GetPaymentPrompt(pmi);
            if (pm is null)
                return null;
            var handler = ((LNURLPayPaymentHandler)_handlers[pmi]);
            var paymentMethodDetails = handler.ParsePaymentPromptDetails(pm.Details);
            bool updatePaymentMethodDetails = false;
            List<string> searchTerms = new List<string>();
            if (lnUrlMetadata.TryGetValue("text/identifier", out var lnAddress) && lnAddress is not null)
            {
                paymentMethodDetails.ConsumedLightningAddress = lnAddress;
                searchTerms.Add(lnAddress);
                updatePaymentMethodDetails = true;
            }

            if (!lnUrlMetadata.ContainsKey("text/plain"))
            {
                SetLNUrlDescriptionMetadata(lnUrlMetadata, store, blob, i.Metadata);
            }

            lnurlRequest.Tag = "payRequest";
            lnurlRequest.CommentAllowed = lnUrlMethod.LUD12Enabled ? 2000 : 0;
            lnurlRequest.Callback = GetLNURLForInvoiceCallback(cryptoCode, i.Id);
            lnurlRequest.Metadata = JsonConvert.SerializeObject(lnUrlMetadata.Select(kv => new[] { kv.Key, kv.Value }));
            if (i.Type != InvoiceType.TopUp)
            {
                lnurlRequest.MinSendable = LightMoney.Coins(pm.Calculate().Due);
                if (!allowOverpay)
                    lnurlRequest.MaxSendable = lnurlRequest.MinSendable;
            }

            NormalizeSendable(lnurlRequest);

            lnurlRequest = await _pluginHookService.ApplyFilter("modify-lnurlp-request", lnurlRequest) as LNURLPayRequest;
            if (paymentMethodDetails.PayRequest is null)
            {
                paymentMethodDetails.PayRequest = lnurlRequest;
                updatePaymentMethodDetails = true;
            }
            if (updatePaymentMethodDetails)
            {
                pm.Details = JToken.FromObject(paymentMethodDetails, handler.Serializer);
                await _invoiceRepository.UpdatePaymentDetails(i.Id, handler, paymentMethodDetails);
                await _invoiceRepository.AddSearchTerms(i.Id, searchTerms);
                _eventAggregator.Publish(new InvoiceNewPaymentDetailsEvent(i.Id, paymentMethodDetails, pmi));
            }
            return lnurlRequest;
        }

        private Uri GetLNURLForInvoiceCallback(string cryptoCode, string invoiceId)
        => new Uri(_linkGenerator.GetUriByAction(
                        action: nameof(GetLNURLForInvoice),
                        controller: "UILNURL",
                        values: new { cryptoCode, invoiceId }, Request.GetRequestBaseUrl()));

        private void SetLNUrlDescriptionMetadata(Dictionary<string, string> lnUrlMetadata, Data.StoreData store, StoreBlob blob, InvoiceMetadata invoiceMetadata)
        {
            var template = new TextTemplate(blob.LightningDescriptionTemplate)
            {
                NotFoundReplacement = path => $"{{{path}}}",
                ParsingErrorReplacement = path => $"{{{path}}}"
            };
            var invoiceDescription = template.Render(new JObject
            {
                ["StoreName"] = store.StoreName,
                ["ItemDescription"] = invoiceMetadata?.ItemDesc,
                ["OrderId"] = invoiceMetadata?.OrderId
            });
            lnUrlMetadata.Add("text/plain", invoiceDescription);
        }

        private static void NormalizeSendable(LNURLPayRequest lnurlRequest)
        {
            // We don't think BTCPay handle well 0 sats payments, just in case make it minimum one sat.
            if (lnurlRequest.MinSendable is null || lnurlRequest.MinSendable < LightMoney.Satoshis(1.0m))
                lnurlRequest.MinSendable = LightMoney.Satoshis(1.0m);

            if (lnurlRequest.MaxSendable is null)
                lnurlRequest.MaxSendable = LightMoney.FromUnit(6.12m, LightMoneyUnit.BTC);
            if (lnurlRequest.MaxSendable < lnurlRequest.MinSendable)
                lnurlRequest.MaxSendable = lnurlRequest.MinSendable;
        }

        PaymentMethodId GetLNUrlPaymentMethodId(string cryptoCode, Data.StoreData store, out LNURLPaymentMethodConfig lnUrlSettings)
        {
            lnUrlSettings = null;
            var network = GetNetwork(cryptoCode);
            if (network is null || !network.SupportLightning)
                return null;
            var pmi = PaymentTypes.LNURL.GetPaymentMethodId(cryptoCode);
            var lnpmi = PaymentTypes.LN.GetPaymentMethodId(cryptoCode);
            var lnUrlMethod = store.GetPaymentMethodConfig<LNURLPaymentMethodConfig>(pmi, _handlers);
            var lnMethod = store.GetPaymentMethodConfig<LightningPaymentMethodConfig>(lnpmi, _handlers);
            if (lnUrlMethod is null || lnMethod is null)
                return null;
            var blob = store.GetStoreBlob();
            if (blob.GetExcludedPaymentMethods().Match(pmi) || blob.GetExcludedPaymentMethods().Match(lnpmi))
                return null;
            lnUrlSettings = lnUrlMethod;
            return pmi;
        }

        [HttpGet("pay/i/{invoiceId}")]
        [EnableCors(CorsPolicies.All)]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> GetLNURLForInvoice(string invoiceId, string cryptoCode,
            [FromQuery] long? amount = null, string comment = null)
        {
            var network = GetNetwork(cryptoCode);
            if (network is null || !network.SupportLightning)
            {
                return NotFound();
            }

            var i = await _invoiceRepository.GetInvoice(invoiceId, true);
            if (i is null)
                return NotFound();

            var store = await _storeRepository.FindStore(i.StoreId);
            if (store is null)
                return NotFound();

            if (i.Status == InvoiceStatus.New)
            {
                var pmi = GetLNUrlPaymentMethodId(cryptoCode, store, out var lnurlSupportedPaymentMethod);
                if (pmi is null)
                    return NotFound();
                var handler = ((LNURLPayPaymentHandler)_handlers[pmi]);
                var lightningPaymentMethod = i.GetPaymentPrompt(pmi);
                if (lightningPaymentMethod is null)
                {
                    if (!await _invoiceActivator.ActivateInvoicePaymentMethod(i.Id, pmi))
                        return NotFound();
                    i = await _invoiceRepository.GetInvoice(invoiceId, true);
                    lightningPaymentMethod = i.GetPaymentPrompt(pmi)!;
                }
                var promptDetails = handler.ParsePaymentPromptDetails(lightningPaymentMethod.Details);
                var lnConfig = _handlers.GetLightningConfig(store, network);
                if (lnConfig is null)
                    return NotFound();

                LNURLPayRequest lnurlPayRequest = promptDetails.PayRequest;
                var blob = store.GetStoreBlob();
                if (promptDetails.PayRequest is null)
                {
                    lnurlPayRequest = await CreateLNUrlRequestFromInvoice(cryptoCode, i, store, blob, allowOverpay: false);
                    if (lnurlPayRequest is null)
                        return NotFound();
                }
                else
                {
                    lnurlPayRequest.Callback = GetLNURLForInvoiceCallback(cryptoCode, i.Id);
                }

                if (amount is null)
                    return Ok(lnurlPayRequest);

                var amt = new LightMoney(amount.Value);
                if (amt < lnurlPayRequest.MinSendable || amount > lnurlPayRequest.MaxSendable)
                    return BadRequest(new LNUrlStatusResponse { Status = "ERROR", Reason = "Amount is out of bounds." });

                LNURLPayRequest.LNURLPayRequestCallbackResponse.ILNURLPayRequestSuccessAction successAction = null;
                if ((i.ReceiptOptions?.Enabled ?? blob.ReceiptOptions.Enabled) is true)
                {
                    successAction =
                        new LNURLPayRequest.LNURLPayRequestCallbackResponse.LNURLPayRequestSuccessActionUrl
                        {
                            Tag = "url",
                            Description = StringLocalizer["Thank you for your purchase. Here is your receipt"],
                            Url = _linkGenerator.GetUriByAction(
                                nameof(UIInvoiceController.InvoiceReceipt),
                                "UIInvoice",
                                new { invoiceId },
                                Request.Scheme,
                                Request.Host,
                                Request.PathBase)
                        };
                }

                bool updatePaymentMethod = false;
                if (lnurlSupportedPaymentMethod.LUD12Enabled)
                {
                    comment = comment?.Truncate(2000);
                    if (promptDetails.ProvidedComment != comment)
                    {
                        promptDetails.ProvidedComment = comment;
                        updatePaymentMethod = true;
                    }
                }
                ILightningClient replacementClient = null;
                string replacedInvoiceId = null;
                if (string.IsNullOrEmpty(lightningPaymentMethod.Destination) || promptDetails.GeneratedBoltAmount != amt)
                {
                    if (!await _rateLimitService.Throttle(ZoneLimits.PublicInvoices, $"lnurl-invoice:{invoiceId}", HttpContext.RequestAborted))
                        return BadRequest(new LNUrlStatusResponse
                        {
                            Status = "ERROR",
                            Reason = "Too many requests, please try again later."
                        });
                    replacedInvoiceId = promptDetails.InvoiceId;

                    LightningInvoice invoice;
                    try
                    {
                        replacementClient = _handlers.GetLightningHandler(network).CreateLightningClient(lnConfig);
                        var expiry = i.ExpirationTime.ToUniversalTime() - DateTimeOffset.UtcNow;
                        HttpContext.Items.Add(nameof(invoiceId), invoiceId);
                        var description = (await _pluginHookService.ApplyFilter("modify-lnurlp-description", lnurlPayRequest.Metadata)) as string;
                        if (description is null)
                            return NotFound();

                        var param = new CreateInvoiceParams(amt, description, expiry)
                        {
                            PrivateRouteHints = blob.LightningPrivateRouteHints,
                            DescriptionHashOnly = true
                        };
                        invoice = await replacementClient.CreateInvoice(param);
                    }
                    catch (Exception ex)
                    {
                        return BadRequest(new LNUrlStatusResponse
                        {
                            Status = "ERROR",
                            Reason = "Lightning node could not generate invoice"
                        });
                    }

                    lightningPaymentMethod.Destination = invoice.BOLT11;
                    promptDetails.PaymentHash = invoice.GetPaymentHash(network.NBitcoinNetwork);
                    promptDetails.Preimage = string.IsNullOrEmpty(invoice.Preimage) ? null : uint256.Parse(invoice.Preimage);
                    promptDetails.InvoiceId = invoice.Id;
                    promptDetails.GeneratedBoltAmount = amt;
                    lightningPaymentMethod.Details = JToken.FromObject(promptDetails, handler.Serializer);
                    updatePaymentMethod = true;
                }

                if (updatePaymentMethod)
                {
                    var trackedDestinations = promptDetails.PaymentHash is not null
                        ? new[] { promptDetails.PaymentHash.ToString().ToLowerInvariant() }
                        : null;
                    await _invoiceRepository.UpdatePrompt(invoiceId, lightningPaymentMethod, trackedDestinations);
                    if (replacementClient is not null &&
                        !string.IsNullOrEmpty(replacedInvoiceId) &&
                        replacedInvoiceId != promptDetails.InvoiceId)
                    {
                        await replacementClient.TryCancelInvoice(replacedInvoiceId);
                    }
                    _eventAggregator.Publish(new InvoiceNewPaymentDetailsEvent(invoiceId, promptDetails, pmi));
                }

                var callbackResponse = JObject.FromObject(new LNURLPayRequest.LNURLPayRequestCallbackResponse
                {
                    Disposable = true,
                    Routes = Array.Empty<string>(),
                    Pr = lightningPaymentMethod.Destination,
                    SuccessAction = successAction
                });

                // LUD-21: Add verify URL if enabled
                if (lnurlSupportedPaymentMethod.LUD21Enabled &&
                    promptDetails.PaymentHash is not null)
                {
                    callbackResponse["verify"] = _linkGenerator.GetUriByAction(
                        nameof(LnurlPayVerify), "UILNURL",
                        new { paymentHash = promptDetails.PaymentHash.ToString().ToLowerInvariant() },
                        Request.Scheme, Request.Host, Request.PathBase);
                }

                return Ok(callbackResponse);
            }

            return BadRequest(new LNUrlStatusResponse
            {
                Status = "ERROR",
                Reason = "Invoice not in a valid payable state"
            });
        }

        [Authorize(AuthenticationSchemes = AuthenticationSchemes.Cookie)]
        [Authorize(Policy = Policies.CanModifyStoreSettings, AuthenticationSchemes = AuthenticationSchemes.Cookie)]
        [HttpGet("~/stores/{storeId}/plugins/lightning-address")]
        public async Task<IActionResult> EditLightningAddress(string storeId)
        {
            if (ControllerContext.HttpContext.GetStoreData().GetEnabledPaymentIds()
                .All(id => _handlers.TryGet(id) is not LNURLPayPaymentHandler))
            {
                TempData.SetStatusMessageModel(new StatusMessageModel
                {
                    Message = StringLocalizer["LNURL is required for lightning addresses but has not yet been enabled."].Value,
                    Severity = StatusMessageModel.StatusSeverity.Error
                });
                return RedirectToAction(nameof(UIStoresController.GeneralSettings), "UIStores", new { storeId });
            }

            var addresses =
                await _lightningAddressService.Get(new LightningAddressQuery() { StoreIds = new[] { storeId } });

            return View(new EditLightningAddressVM
            {
                Items = addresses.Select(s =>
                    {
                        var blob = s.GetBlob();
                        return new EditLightningAddressVM.EditLightningAddressItem
                        {
                            Max = blob.Max,
                            Min = blob.Min,
                            CurrencyCode = blob.CurrencyCode,
                            StoreId = storeId,
                            Username = s.Username,
                            InvoiceMetadata = blob.InvoiceMetadata?.ToString(Formatting.Indented)
                        };
                    }
                ).ToList()
            });
        }


        [Authorize(AuthenticationSchemes = AuthenticationSchemes.Cookie)]
        [Authorize(Policy = Policies.CanModifyStoreSettings, AuthenticationSchemes = AuthenticationSchemes.Cookie)]
        [HttpPost("~/stores/{storeId}/plugins/lightning-address")]
        public async Task<IActionResult> EditLightningAddress(string storeId, [FromForm] EditLightningAddressVM vm,
            string command, [FromServices] CurrencyNameTable currencyNameTable)
        {
            if (command == "add")
            {
                if (!string.IsNullOrEmpty(vm.Add.CurrencyCode) &&
                    currencyNameTable.GetCurrencyData(vm.Add.CurrencyCode, false) is null)
                {
                    vm.AddModelError(addressVm => addressVm.Add.CurrencyCode, StringLocalizer["Currency is invalid"], this);
                }

                if (vm.Add.Min is { } min && vm.Add.Max is { } max && min > max)
                {
                    vm.AddModelError(addressVm => addressVm.Add.Max,
                        StringLocalizer["Maximum must be greater than or equal to minimum"], this);
                }

                JObject metadata = null;
                if (!string.IsNullOrEmpty(vm.Add.InvoiceMetadata))
                {
                    try
                    {
                        metadata = JsonParser.ParseObject(vm.Add.InvoiceMetadata);
                    }
                    catch (Exception)
                    {
                        vm.AddModelError(addressVm => addressVm.Add.InvoiceMetadata, StringLocalizer["Metadata must be a valid JSON object"], this);
                    }
                }
                if (!ModelState.IsValid)
                {
                    return View(vm);
                }


                if (await _lightningAddressService.Set(new LightningAddressData()
                {
                    StoreDataId = storeId,
                    Username = vm.Add.Username
                }.SetBlob(new LightningAddressDataBlob()
                {
                    Max = vm.Add.Max,
                    Min = vm.Add.Min,
                    CurrencyCode = vm.Add.CurrencyCode,
                    InvoiceMetadata = metadata
                })))
                {
                    TempData.SetStatusMessageModel(new StatusMessageModel
                    {
                        Severity = StatusMessageModel.StatusSeverity.Success,
                        Message = StringLocalizer["Lightning address added successfully."].Value
                    });
                }
                else
                {
                    vm.AddModelError(addressVm => addressVm.Add.Username, StringLocalizer["Username is already taken"], this);

                    if (!ModelState.IsValid)
                    {
                        return View(vm);
                    }
                }
                return RedirectToAction("EditLightningAddress");
            }

            if (command.StartsWith("remove", StringComparison.InvariantCultureIgnoreCase))
            {
                var index = command.Substring(command.IndexOf(":", StringComparison.InvariantCultureIgnoreCase) + 1);
                if (await _lightningAddressService.Remove(index, storeId))
                {
                    TempData.SetStatusMessageModel(new StatusMessageModel
                    {
                        Severity = StatusMessageModel.StatusSeverity.Success,
                        Message = StringLocalizer["Lightning address {0} removed successfully.", index].Value
                    });
                    return RedirectToAction("EditLightningAddress");
                }
                else
                {
                    vm.AddModelError(addressVm => addressVm.Add.Username, StringLocalizer["Username could not be removed"], this);

                    if (!ModelState.IsValid)
                    {
                        return View(vm);
                    }
                }
            }

            return View(vm);

        }
    }
}
