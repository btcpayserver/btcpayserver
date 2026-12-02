#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Constants;
using BTCPayServer.Abstractions.Extensions;
using BTCPayServer.BIP78.Sender;
using BTCPayServer.Client.Models;
using BTCPayServer.Data;
using BTCPayServer.HostedServices;
using BTCPayServer.Plugins.Wallets;
using BTCPayServer.Plugins.Wallets.Views.ViewModels;
using BTCPayServer.Payments;
using BTCPayServer.Payments.Bitcoin;
using BTCPayServer.Payments.PayJoin;
using BTCPayServer.Payments.PayJoin.Sender;
using BTCPayServer.Services;
using BTCPayServer.Services.Invoices;
using BTCPayServer.Services.Wallets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NBitcoin;
using NBitcoin.Payment;
using NBitcoin.RPC;
using NBXplorer;
using NBXplorer.Models;
using Newtonsoft.Json.Linq;
using StoreData = BTCPayServer.Data.StoreData;

namespace BTCPayServer.Controllers.Greenfield
{
    [ApiController]
    [Authorize(AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
    [EnableCors(CorsPolicies.All)]
    public class GreenfieldStoreOnChainWalletsController(
        IAuthorizationService authorizationService,
        BTCPayWalletProvider btcPayWalletProvider,
        PaymentMethodHandlerDictionary handlers,
        WalletRepository walletRepository,
        ExplorerClientProvider explorerClientProvider,
        NBXplorerDashboard nbXplorerDashboard,
        PoliciesSettings policiesSettings,
        UIWalletsController walletsController,
        PayjoinClient payjoinClient,
        WalletReceiveService walletReceiveService,
        IFeeProviderFactory feeProviderFactory,
        WalletHistogramService walletHistogramService,
        TransactionLinkProviders transactionLinkProviders)
        : ControllerBase
    {
        private StoreData Store => HttpContext.GetStoreData();

        public PoliciesSettings PoliciesSettings { get; } = policiesSettings;

        [Authorize(Policy = WalletPolicies.CanViewWallet, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpGet("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet")]
        public async Task<IActionResult> ShowOnChainWalletOverview(string storeId, string paymentMethodId)
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network,
                    out var derivationScheme, out var actionResult))
                return actionResult;

            var wallet = btcPayWalletProvider.GetWallet(network);
            var balance = await wallet.GetBalance(derivationScheme.AccountDerivation);

            return Ok(new OnChainWalletOverviewData()
            {
                Label = derivationScheme.Label ?? "",
                Balance = balance.Total.GetValue(network),
                UnconfirmedBalance = balance.Unconfirmed.GetValue(network),
                ConfirmedBalance = balance.Confirmed.GetValue(network),
            });
        }

        [Authorize(Policy = WalletPolicies.CanViewWallet, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpGet("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/histogram")]
        public async Task<IActionResult> GetOnChainWalletHistogram(string storeId, string paymentMethodId, [FromQuery] string? type = null)
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network, out _, out var actionResult))
                return actionResult;

            var walletId = new WalletId(storeId, network.CryptoCode);
            Enum.TryParse<HistogramType>(type, true, out var histType);
            var data = await walletHistogramService.GetHistogram(Store, walletId, histType);
            if (data == null) return this.CreateAPIError(404, "histogram-not-found", "The wallet histogram was not found.");

            return Ok(new HistogramData
            {
                Type = data.Type,
                Balance = data.Balance,
                Series = data.Series,
                Labels = data.Labels
            });
        }

        [Authorize(Policy = WalletPolicies.CanViewWallet, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpGet("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/feerate")]
        public async Task<IActionResult> GetOnChainFeeRate(string storeId, string paymentMethodId, int? blockTarget = null)
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network,
                    out _, out var actionResult))
                return actionResult;

            var feeRateTarget = blockTarget ?? Store.GetStoreBlob().RecommendedFeeBlockTarget;
            return Ok(new OnChainWalletFeeRateData()
            {
                FeeRate = await feeProviderFactory.CreateFeeProvider(network)
                    .GetFeeRateAsync(feeRateTarget),
            });
        }

        [Authorize(Policy = WalletPolicies.CanViewWallet, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpGet("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/address")]
        public async Task<IActionResult> GetOnChainWalletReceiveAddress(string storeId, string paymentMethodId,
            bool forceGenerate = false)
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network,
                    out var derivationScheme, out var actionResult))
                return actionResult;

            var kpi = await walletReceiveService.GetOrGenerate(new WalletId(storeId, network.CryptoCode), forceGenerate);
            if (kpi is null)
            {
                return BadRequest();
            }

            var bip21 = network.GenerateBIP21(kpi.Address?.ToString(), null);
            var allowedPayjoin = derivationScheme.IsHotWallet && Store.GetStoreBlob().PayJoinEnabled;
            if (allowedPayjoin)
            {
                var endpoint = Url.ActionAbsolute(Request, nameof(PayJoinEndpointController.Submit), "PayJoinEndpoint",
                        new { network.CryptoCode }).ToString();
                bip21.QueryParams.Add(PayjoinClient.BIP21EndpointKey, endpoint);
            }

            return Ok(new OnChainWalletAddressData()
            {
                Address = kpi.Address?.ToString(),
                PaymentLink = bip21.ToString(),
                KeyPath = kpi.KeyPath
            });
        }

        [Authorize(Policy = WalletPolicies.CanManageWalletTransactions, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpDelete("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/address")]
        public async Task<IActionResult> UnReserveOnChainWalletReceiveAddress(string storeId, string paymentMethodId)
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network,
                    out _, out var actionResult))
                return actionResult;

            var addr = await walletReceiveService.UnReserveAddress(new WalletId(storeId, network.CryptoCode));
            if (addr is null)
            {
                return this.CreateAPIError("no-reserved-address",
                    $"There was no reserved address for {network.CryptoCode} on this store.");
            }

            return Ok();
        }

        [Authorize(Policy = WalletPolicies.CanViewWallet, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpGet("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/transactions")]
        public async Task<IActionResult> ShowOnChainWalletTransactions(
            string storeId,
            string paymentMethodId,
            [FromQuery] TransactionStatus[]? statusFilter = null,
            [FromQuery] string? labelFilter = null,
            [FromQuery] int skip = 0,
            [FromQuery] int limit = int.MaxValue,
            CancellationToken cancellationToken = default
        )
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network,
                    out var derivationScheme, out var actionResult))
                return actionResult;

            var wallet = btcPayWalletProvider.GetWallet(network);
            var walletId = new WalletId(storeId, network.CryptoCode);
            var walletTransactionsInfoAsync = await walletRepository.GetWalletTransactionsInfo(walletId, (string[]?)null);

            var preFiltering = true;
            if (statusFilter?.Any() is true || !string.IsNullOrWhiteSpace(labelFilter))
                preFiltering = false;
            var txs = await wallet.FetchTransactionHistory(derivationScheme.AccountDerivation, preFiltering ? skip : 0,
                preFiltering ? limit : int.MaxValue, cancellationToken: cancellationToken);
            if (!preFiltering)
            {
                var filteredList = new List<TransactionHistoryLine>(txs.Count);
                foreach (var t in txs)
                {
                    if (!string.IsNullOrWhiteSpace(labelFilter))
                    {
                        walletTransactionsInfoAsync.TryGetValue(t.TransactionId.ToString(), out var transactionInfo);
                        if (transactionInfo?.LabelColors.ContainsKey(labelFilter) is not true)
                            continue;
                    }

                    if (statusFilter?.Any() is true)
                    {
                        var status = t.Confirmations != 0 ? TransactionStatus.Confirmed : TransactionStatus.Unconfirmed;
                        if (!statusFilter.Contains(status))
                            continue;
                    }

                    filteredList.Add(t);
                }

                txs = filteredList.Skip(skip).Take(limit).ToList();
            }

            var result = txs.Select(information =>
            {
                walletTransactionsInfoAsync.TryGetValue(information.TransactionId.ToString(), out var transactionInfo);
                return ToModel(transactionInfo, information, wallet);
            }).ToList();
            return Ok(result);
        }

        [Authorize(Policy = WalletPolicies.CanViewWallet, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpGet("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/transactions/{transactionId}")]
        public async Task<IActionResult> GetOnChainWalletTransaction(string storeId, string paymentMethodId,
            string transactionId)
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network,
                    out var derivationScheme, out var actionResult))
                return actionResult;

            var wallet = btcPayWalletProvider.GetWallet(network);
            var tx = uint256.TryParse(transactionId, out var transactionHash)
                ? await wallet.FetchTransaction(derivationScheme.AccountDerivation, transactionHash)
                : null;
            if (tx is null)
            {
                return this.CreateAPIError(404, "transaction-not-found", "The transaction was not found.");
            }

            var canonicalTransactionId = transactionHash.ToString();
            var walletId = new WalletId(storeId, network.CryptoCode);
            var transactionIds = transactionId == canonicalTransactionId
                ? new[] { transactionId }
                : new[] { transactionId, canonicalTransactionId };
            var walletTransactionsInfo = await walletRepository.GetWalletTransactionsInfo(walletId, transactionIds);
            // Preserve existing exact-ID metadata, including objects created through the generic wallet API.
            if (!walletTransactionsInfo.TryGetValue(transactionId, out var transactionInfo))
                walletTransactionsInfo.TryGetValue(canonicalTransactionId, out transactionInfo);

            return Ok(ToModel(transactionInfo, tx, wallet));
        }

        [Authorize(Policy = WalletPolicies.CanManageWalletTransactions, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpPatch(
            "~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/transactions/{transactionId}")]
        public async Task<IActionResult> PatchOnChainWalletTransaction(
            string storeId,
            string paymentMethodId,
            string transactionId,
            [FromBody] PatchOnChainTransactionRequest request,
            bool force = false
        )
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network,
                    out var derivationScheme, out var actionResult))
                return actionResult;

            var wallet = btcPayWalletProvider.GetWallet(network);
            if (!uint256.TryParse(transactionId, out var transactionHash))
            {
                return this.CreateAPIError(404, "transaction-not-found", "The transaction was not found.");
            }
            var tx = await wallet.FetchTransaction(derivationScheme.AccountDerivation, transactionHash);
            if (!force && tx is null)
            {
                return this.CreateAPIError(404, "transaction-not-found", "The transaction was not found.");
            }

            var canonicalTransactionId = transactionHash.ToString();
            var walletId = new WalletId(storeId, network.CryptoCode);
            var txObjectIds = new List<WalletObjectId>
            {
                new(walletId, WalletObjectData.Types.Tx, canonicalTransactionId)
            };
            if (transactionId != canonicalTransactionId)
            {
                var requestedObjectId = new WalletObjectId(walletId, WalletObjectData.Types.Tx, transactionId);
                // Keep existing exact-ID metadata in sync with explicitly supplied fields without creating new aliases.
                if (await walletRepository.GetWalletObject(requestedObjectId, includeNeighbours: false) is not null)
                    txObjectIds.Add(requestedObjectId);
            }

            if (request.Comment != null)
            {
                await walletRepository.SetWalletObjectComment(txObjectIds.ToArray(), request.Comment);
            }

            if (request.Labels != null)
            {
                var labels = request.Labels.ToArray();
                await walletRepository.AddWalletObjectLabels(txObjectIds.Select(id => (id, labels)).ToArray());
            }

            var walletTransactionsInfo = await walletRepository.GetWalletTransactionsInfo(walletId,
                txObjectIds.Select(id => id.Id).ToArray());
            if (!walletTransactionsInfo.TryGetValue(transactionId, out var transactionInfo))
                walletTransactionsInfo.TryGetValue(canonicalTransactionId, out transactionInfo);

            if (tx is null)
            {
                return Ok(new OnChainWalletTransactionData
                {
                    TransactionHash = transactionHash,
                    Comment = transactionInfo?.Comment ?? string.Empty,
#pragma warning disable CS0612 // Type or member is obsolete
                    Labels = transactionInfo?.LegacyLabels ?? new Dictionary<string, LabelData>()
#pragma warning restore CS0612 // Type or member is obsolete
                });
            }

            return Ok(ToModel(transactionInfo, tx, wallet));
        }

        [Authorize(Policy = WalletPolicies.CanViewWallet, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpGet("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/utxos")]
        public async Task<IActionResult> GetOnChainWalletUTXOs(string storeId, string paymentMethodId)
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network,
                    out var derivationScheme, out var actionResult))
                return actionResult;

            var wallet = btcPayWalletProvider.GetWallet(network);

            var walletId = new WalletId(storeId, network.CryptoCode);
            var utxos = await wallet.GetUnspentCoins(derivationScheme.AccountDerivation);
            var walletTransactionsInfoAsync = await walletRepository.GetWalletTransactionsInfo(walletId,
                utxos.SelectMany(GetWalletObjectsQuery.Get).Distinct().ToArray());
            var pmi = PaymentMethodId.Parse(paymentMethodId);
            return Ok(utxos.Select(coin =>
                {
                    walletTransactionsInfoAsync.TryGetValue(coin.OutPoint.Hash.ToString(), out var info1);
                    walletTransactionsInfoAsync.TryGetValue(coin.Address.ToString(), out var info2);
                    walletTransactionsInfoAsync.TryGetValue(coin.OutPoint.ToString(), out var info3);
                    var info = walletRepository.Merge(info1, info2, info3);

                    return new OnChainWalletUTXOData()
                    {
                        Outpoint = coin.OutPoint,
                        Amount = coin.Value.GetValue(network),
                        Comment = info?.Comment,
#pragma warning disable CS0612 // Type or member is obsolete
                        Labels = info?.LegacyLabels ?? new Dictionary<string, LabelData>(),
#pragma warning restore CS0612 // Type or member is obsolete
                        Link = transactionLinkProviders.GetTransactionLink(pmi, coin.OutPoint.ToString()),
                        Timestamp = coin.Timestamp,
                        KeyPath = coin.KeyPath,
                        Confirmations = coin.Confirmations,
                        Address = coin.Address.ToString()
                    };
                }).ToList()
            );
        }

        [Authorize(Policy = WalletPolicies.CanCreateWalletTransactions, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpPost("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/transactions")]
        public async Task<IActionResult> CreateOnChainTransaction(string storeId, string paymentMethodId,
            [FromBody] CreateOnChainTransactionRequest request)
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network,
                    out var derivationScheme, out var actionResult))
                return actionResult;

            if (network.ReadonlyWallet)
            {
                return this.CreateAPIError(503, "not-available",
                    $"This network only support read-only features");
            }

            if (!(await authorizationService.AuthorizeAsync(User, storeId, WalletPolicies.CanSignWalletTransactions)).Succeeded ||
                (request.ProceedWithBroadcast &&
                 !(await authorizationService.AuthorizeAsync(User, storeId, WalletPolicies.CanBroadcastWalletTransactions)).Succeeded))
                return Forbid();

            // Only enforce the hot wallet policy when we are actually signing on the server.
            if (request.SignWithSeed && !(await CanUseHotWallet()).CanCreateHotWallet)
            {
                return this.CreateAPIError(503, "not-available",
                    $"You need to allow non-admins to use hotwallets for their stores (in /server/policies)");
            }

            if (request.Destinations == null || !request.Destinations.Any())
            {
                ModelState.AddModelError(
                    nameof(request.Destinations),
                    "At least one destination must be specified"
                );

                return this.CreateValidationError(ModelState);
            }

            if (request.SelectedInputs != null && request.ExcludeUnconfirmed == true)
            {
                ModelState.AddModelError(
                    nameof(request.ExcludeUnconfirmed),
                    "Can't automatically exclude unconfirmed UTXOs while selection custom inputs"
                );

                return this.CreateValidationError(ModelState);
            }

            if (!request.SignWithSeed && request.ProceedWithBroadcast)
            {
                ModelState.AddModelError(nameof(request.ProceedWithBroadcast),
                    "Cannot request broadcast when signing is disabled (signWithSeed = false).");
            }

            var explorerClient = explorerClientProvider.GetExplorerClient(network);
            var wallet = btcPayWalletProvider.GetWallet(network);

            var utxos = await wallet.GetUnspentCoins(derivationScheme.AccountDerivation, request.ExcludeUnconfirmed);
            if (request.SelectedInputs != null || !utxos.Any())
            {
                utxos = utxos.Where(coin => request.SelectedInputs?.Contains(coin.OutPoint) ?? true)
                    .ToArray();
                if (utxos.Any() is false)
                {
                    //no valid utxos selected
                    request.AddModelError(transactionRequest => transactionRequest.SelectedInputs,
                        "There are no available utxos based on your request", this);
                }
            }

            var balanceAvailable = utxos.Sum(coin => coin.Value.GetValue(network));

            var subtractFeesOutputsCount = new List<int>();
            var subtractFees = request.Destinations.Any(o => o.SubtractFromAmount);
            int? payjoinOutputIndex = null;
            var sum = 0m;
            var outputs = new List<WalletSendModel.TransactionOutput>();
            for (var index = 0; index < request.Destinations.Count; index++)
            {
                var destination = request.Destinations[index];

                if (destination.SubtractFromAmount)
                {
                    subtractFeesOutputsCount.Add(index);
                }

                BitcoinUrlBuilder? bip21 = null;
                var amount = destination.Amount;
                if (amount.GetValueOrDefault(0) <= 0)
                {
                    amount = null;
                }

                var address = string.Empty;
                try
                {
                    bip21 = new BitcoinUrlBuilder(destination.Destination, network.NBitcoinNetwork);
                    amount ??= bip21.Amount?.GetValue(network);
                    if (bip21.Address is null)
                        request.AddModelError(transactionRequest => transactionRequest.Destinations[index],
                            "This BIP21 destination is missing a bitcoin address", this);
                    else
                        address = bip21.Address.ToString();
                    if (destination.SubtractFromAmount)
                    {
                        request.AddModelError(transactionRequest => transactionRequest.Destinations[index],
                            "You cannot use a BIP21 destination along with SubtractFromAmount", this);
                    }
                }
                catch (FormatException)
                {
                    try
                    {
                        address = BitcoinAddress.Create(destination.Destination, network.NBitcoinNetwork).ToString();
                    }
                    catch (Exception)
                    {
                        request.AddModelError(transactionRequest => transactionRequest.Destinations[index],
                            "Destination must be a BIP21 payment link or an address", this);
                    }
                }

                if (amount is null || amount <= 0)
                {
                    request.AddModelError(transactionRequest => transactionRequest.Destinations[index],
                        "Amount must be specified or destination must be a BIP21 payment link, and greater than 0",
                        this);
                }

                if (request.ProceedWithBroadcast &&
                    request.ProceedWithPayjoin &&
                    bip21?.UnknownParameters?.ContainsKey(PayjoinClient.BIP21EndpointKey) is true)
                {
                    payjoinOutputIndex = index;
                }

                outputs.Add(new WalletSendModel.TransactionOutput()
                {
                    DestinationAddress = address,
                    Amount = amount,
                    SubtractFeesFromOutput = destination.SubtractFromAmount
                });
                sum += destination.Amount ?? 0;
            }

            if (subtractFeesOutputsCount.Count > 1)
            {
                foreach (var subtractFeesOutput in subtractFeesOutputsCount)
                {
                    request.AddModelError(model => model.Destinations[subtractFeesOutput].SubtractFromAmount,
                        "You can only subtract fees from one destination", this);
                }
            }
            if (balanceAvailable < sum)
            {
                request.AddModelError(transactionRequest => transactionRequest.Destinations,
                    "You are attempting to send more than is available", this);
            }
            else if (balanceAvailable == sum && !subtractFees)
            {
                request.AddModelError(transactionRequest => transactionRequest.Destinations,
                    "You are sending your entire balance, you should subtract the fees from a destination", this);
            }

            var minRelayFee = nbXplorerDashboard.Get(network.CryptoCode).Status.BitcoinStatus?.MinRelayTxFee ??
                              new FeeRate(1.0m);
            if (request.FeeRate != null && request.FeeRate < minRelayFee)
            {
                ModelState.AddModelError(nameof(request.FeeRate),
                    "The fee rate specified is lower than the current minimum relay fee");
            }

            if (!ModelState.IsValid)
            {
                return this.CreateValidationError(ModelState);
            }

            CreatePSBTResponse psbt;
            try
            {
                psbt = await walletsController.CreatePSBT(storeId, network, derivationScheme,
                    new WalletSendModel()
                    {
                        SelectedInputs = request.SelectedInputs?.Select(point => point.ToString()),
                        Outputs = outputs,
                        AlwaysIncludeNonWitnessUTXO = derivationScheme.DefaultIncludeNonWitnessUtxo,
                        InputSelection = request.SelectedInputs?.Any() is true,
                        FeeSatoshiPerByte = request.FeeRate?.SatoshiPerByte,
                        NoChange = request.NoChange
                    },
                    CancellationToken.None);
            }
            catch (NBXplorerException ex)
            {
                return this.CreateAPIError(ex.Error.Code, ex.Error.Message);
            }
            catch (NotSupportedException)
            {
                return this.CreateAPIError(503, "not-available", "You need to update your version of NBXplorer");
            }

            derivationScheme.RebaseKeyPaths(psbt.PSBT);

            if (!request.SignWithSeed)
            {
                return Ok(new CreateOnChainTransactionResponse
                {
                    PSBT = psbt.PSBT.ToBase64()
                });
            }

            var signingContext = new SigningContextModel()
            {
                PayJoinBIP21 =
                    payjoinOutputIndex is null
                        ? null
                        : request.Destinations.ElementAt(payjoinOutputIndex.Value).Destination,
                EnforceLowR = psbt.Suggestions?.ShouldEnforceLowR,
                ChangeAddress = psbt.ChangeAddress?.ToString()
            };

            var signingKeyStr = await explorerClient
                .GetMetadataAsync<string>(derivationScheme.AccountDerivation,
                    WellknownMetadataKeys.MasterHDKey);
            if (!derivationScheme.IsHotWallet || signingKeyStr is null)
            {
                var reason = !derivationScheme.IsHotWallet ?
                    "You cannot send from a cold wallet" :
                    "NBXplorer doesn't have the seed of the wallet";

                return this.CreateAPIError(503, "not-available", reason);
            }

            var signingKey = ExtKey.Parse(signingKeyStr, network.NBitcoinNetwork);

            var signingKeySettings = derivationScheme.GetAccountKeySettingsFromRoot(signingKey);
            var rootedKeyPath = signingKeySettings?.GetRootedKeyPath();
            if (rootedKeyPath is null || signingKeySettings is null)
            {
                return this.CreateAPIError(503, "not-available",
                    "The private key saved for this wallet doesn't match the derivation scheme");
            }
            psbt.PSBT.RebaseKeyPaths(signingKeySettings.AccountKey, rootedKeyPath);
            var accountKey = signingKey.Derive(rootedKeyPath.KeyPath);

            if (signingContext?.EnforceLowR is bool v)
                psbt.PSBT.Settings.SigningOptions.EnforceLowR = v;
            else if (psbt.Suggestions?.ShouldEnforceLowR is bool v2)
                psbt.PSBT.Settings.SigningOptions.EnforceLowR = v2;

            var changed = psbt.PSBT.PSBTChanged(() => psbt.PSBT.SignAll(derivationScheme.AccountDerivation, accountKey,
                rootedKeyPath));

            if (!changed)
            {
                return this.CreateAPIError("psbt-signing-error",
                    "Impossible to sign the transaction. Probable cause: Incorrect account key path in wallet settings, PSBT already signed.");
            }

            var signedPSBT = psbt.PSBT.Clone();
            psbt.PSBT.Finalize();
            var transaction = psbt.PSBT.ExtractTransaction();
            var transactionHash = transaction.GetHash();
            if (!request.ProceedWithBroadcast)
            {
                return Ok(new JValue(transaction.ToHex()));
            }

            if (!string.IsNullOrEmpty(signingContext?.PayJoinBIP21))
            {
                try
                {
                    payjoinClient.MinimumFeeRate = minRelayFee;
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                    var payjoinPSBT = await payjoinClient.RequestPayjoin(
                        new BitcoinUrlBuilder(signingContext.PayJoinBIP21, network.NBitcoinNetwork),
                        new PayjoinWallet(derivationScheme),
                        signedPSBT, cts.Token);
                    payjoinPSBT.Settings.SigningOptions =
                        new SigningOptions() { EnforceLowR = !(signingContext?.EnforceLowR is false) };
                    payjoinPSBT = payjoinPSBT.SignAll(derivationScheme.AccountDerivation, accountKey, rootedKeyPath);
                    var balanceChange = payjoinPSBT.GetBalance(derivationScheme.AccountDerivation, signingKey, rootedKeyPath);
                    payjoinPSBT.Finalize();
                    var payjoinTransaction = payjoinPSBT.ExtractTransaction();
                    var hash = payjoinTransaction.GetHash();
                    await walletRepository.AddWalletTransactionAttachment(new WalletId(Store.Id, network.CryptoCode),
                        hash, Attachment.Payjoin());
                    var payjoinBroadcast = await explorerClient.BroadcastAsync(payjoinTransaction, cts.Token);
                    if (IsAcceptedBroadcast(payjoinBroadcast))
                    {
                        return BroadcastTransactionResult(hash, balanceChange.GetValue(network));
                    }
                }
                catch (Exception)
                {
                    //not a critical thing, payjoin is great if possible, fine if not
                }
            }

            var broadcastResult = await explorerClient.BroadcastAsync(transaction);
            if (IsAcceptedBroadcast(broadcastResult))
            {
                if (signingContext?.PayJoinBIP21 is not null)
                {
                    var balanceChange = signedPSBT.GetBalance(derivationScheme.AccountDerivation, signingKey, rootedKeyPath);
                    return BroadcastTransactionResult(transactionHash, balanceChange.GetValue(network));
                }
                return await GetOnChainWalletTransaction(storeId, paymentMethodId, transactionHash.ToString());
            }
            else
            {
                return this.CreateAPIError("broadcast-error", broadcastResult.RPCMessage);
            }
        }

        private static bool IsAcceptedBroadcast(BroadcastResult result) =>
            result.Success || result.RPCCode == RPCErrorCode.RPC_TRANSACTION_ALREADY_IN_CHAIN;

        private IActionResult BroadcastTransactionResult(uint256 hash, decimal balanceChange) =>
            Ok(new OnChainWalletTransactionData
            {
                TransactionHash = hash,
                Amount = balanceChange,
                Timestamp = DateTimeOffset.UtcNow,
                Status = TransactionStatus.Unconfirmed,
                Comment = string.Empty
            });

        [Authorize(Policy = WalletPolicies.CanBroadcastWalletTransactions, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        [HttpPost("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/transactions/broadcast")]
        public async Task<IActionResult> BroadcastOnChainTransaction(string storeId, string paymentMethodId,
            [FromBody] BroadcastOnChainTransactionRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Transaction))
            {
                ModelState.AddModelError(nameof(request.Transaction), "A PSBT or raw transaction is required.");
                return this.CreateValidationError(ModelState);
            }

            if (IsInvalidWalletRequest(paymentMethodId, out var network,
                    out _, out var actionResult))
                return actionResult;

            if (network.ReadonlyWallet)
            {
                return this.CreateAPIError(503, "not-available",
                    $"This network only support read-only features");
            }

            var explorerClient = explorerClientProvider.GetExplorerClient(network);
            Transaction transaction;
            try
            {
                var psbt = PSBT.Parse(request.Transaction, network.NBitcoinNetwork);
                if (!psbt.IsAllFinalized())
                {
                    try
                    {
                        psbt.Finalize();
                    }
                    catch (Exception)
                    {
                        // ignored, checked below
                    }
                }

                if (!psbt.IsAllFinalized())
                {
                    ModelState.AddModelError(nameof(request.Transaction),
                        "The PSBT is not finalized and cannot be broadcast.");
                    return this.CreateValidationError(ModelState);
                }

                transaction = psbt.ExtractTransaction();
            }
            catch (Exception)
            {
                try
                {
                    transaction = Transaction.Parse(request.Transaction, network.NBitcoinNetwork);
                }
                catch (Exception)
                {
                    ModelState.AddModelError(nameof(request.Transaction),
                        "The transaction is not a valid PSBT or raw transaction.");
                    return this.CreateValidationError(ModelState);
                }
            }

            var broadcastResult = await explorerClient.BroadcastAsync(transaction);
            if (broadcastResult.Success)
            {
                return await GetOnChainWalletTransaction(storeId, paymentMethodId,
                    transaction.GetHash().ToString());
            }

            return this.CreateAPIError("broadcast-error", broadcastResult.RPCMessage);
        }

        [HttpGet("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/objects")]
        [Authorize(Policy = WalletPolicies.CanViewWallet, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public async Task<IActionResult> GetOnChainWalletObjects(string storeId, string paymentMethodId, string? type = null, [FromQuery(Name = "ids")] string[]? ids = null, bool? includeNeighbourData = null)
        {
            if (ids?.Length is 0 && !Request.Query.ContainsKey("ids"))
                ids = null;
            if (type is null && ids is not null)
                ModelState.AddModelError(nameof(ids), "If ids is specified, type should be specified");
            if (!ModelState.IsValid)
                return this.CreateValidationError(ModelState);
            if (IsInvalidWalletRequest(paymentMethodId, out var network, out var actionResult))
                return actionResult;
            var walletId = new WalletId(storeId, network.CryptoCode);
            return Ok((await walletRepository.GetWalletObjects(new(walletId, type, ids) { IncludeNeighbours = includeNeighbourData ?? true })).Select(kv => kv.Value).Select(ToModel).ToArray());
        }
        [HttpGet("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/objects/{objectType}/{objectId}")]
        [Authorize(Policy = WalletPolicies.CanViewWallet, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public async Task<IActionResult> GetOnChainWalletObject(string storeId, string paymentMethodId,
            string objectType, string objectId,
            bool? includeNeighbourData = null)
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network, out var actionResult))
                return actionResult;
            var walletId = new WalletId(storeId, network.CryptoCode);
            var wo = await walletRepository.GetWalletObject(new(walletId, objectType, objectId), includeNeighbourData ?? true);
            if (wo is null)
                return WalletObjectNotFound();
            return Ok(ToModel(wo));
        }

        [HttpDelete("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/objects/{objectType}/{objectId}")]
        [Authorize(Policy = WalletPolicies.CanManageWalletTransactions, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public async Task<IActionResult> RemoveOnChainWalletObject(string storeId, string paymentMethodId,
            string objectType, string objectId)
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network, out var actionResult))
                return actionResult;
            var walletId = new WalletId(storeId, network.CryptoCode);
            if (await walletRepository.RemoveWalletObjects(new WalletObjectId(walletId, objectType, objectId)))
                return Ok();
            else
                return WalletObjectNotFound();
        }

        private IActionResult WalletObjectNotFound()
        {
            return this.CreateAPIError(404, "wallet-object-not-found", "This wallet object's can't be found");
        }

        [HttpPost("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/objects")]
        [Authorize(Policy = WalletPolicies.CanManageWalletTransactions, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public async Task<IActionResult> AddOrUpdateOnChainWalletObject(string storeId,
            string paymentMethodId,
            [FromBody] AddOnChainWalletObjectRequest request)
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network, out var actionResult))
                return actionResult;
            if (request?.Type is null)
                ModelState.AddModelError(nameof(request.Type), "Type is required");
            if (request?.Id is null)
                ModelState.AddModelError(nameof(request.Id), "Id is required");
            if (request?.Type == WalletObjectData.Types.Tx && request.Data?["comment"] is { } comment)
            {
                if (comment.Type != JTokenType.String)
                    ModelState.AddModelError(nameof(request.Data), "The transaction comment must be a string");
                else if (comment.Value<string>()?.Length > WalletRepository.MaxCommentSize)
                    ModelState.AddModelError(nameof(request.Data), "The transaction comment is too long");
            }
            if (!ModelState.IsValid)
                return this.CreateValidationError(ModelState);

            var walletId = new WalletId(storeId, network.CryptoCode);

            try
            {
                await walletRepository.SetWalletObject(
                        new WalletObjectId(walletId, request!.Type, request.Id), request.Data);
                return await GetOnChainWalletObject(storeId, network.CryptoCode, request!.Type, request.Id);
            }
            catch (DbUpdateException)
            {
                return WalletObjectNotFound();
            }
        }

        [HttpPost("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/objects/{objectType}/{objectId}/links")]
        [Authorize(Policy = WalletPolicies.CanManageWalletTransactions, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public async Task<IActionResult> AddOrUpdateOnChainWalletLinks(string storeId, string paymentMethodId,
            string objectType, string objectId,
            [FromBody] AddOnChainWalletObjectLinkRequest request)
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network, out var actionResult))
                return actionResult;
            if (request?.Type is null)
                ModelState.AddModelError(nameof(request.Type), "Type is required");
            if (request?.Id is null)
                ModelState.AddModelError(nameof(request.Id), "Id is required");
            if (!ModelState.IsValid)
                return this.CreateValidationError(ModelState);

            var walletId = new WalletId(storeId, network.CryptoCode);
            try
            {
                await walletRepository.SetWalletObjectLink(
                        new WalletObjectId(walletId, objectType, objectId),
                        new WalletObjectId(walletId, request!.Type, request.Id),
                        request?.Data);
                return Ok();
            }
            catch (DbUpdateException)
            {
                return WalletObjectNotFound();
            }
        }

        [HttpDelete("~/api/v1/stores/{storeId}/payment-methods/{paymentMethodId}/wallet/objects/{objectType}/{objectId}/links/{linkType}/{linkId}")]
        [Authorize(Policy = WalletPolicies.CanManageWalletTransactions, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public async Task<IActionResult> RemoveOnChainWalletLink(string storeId, string paymentMethodId,
            string objectType, string objectId,
            string linkType, string linkId)
        {
            if (IsInvalidWalletRequest(paymentMethodId, out var network, out var actionResult))
                return actionResult;
            var walletId = new WalletId(storeId, network.CryptoCode);
            if (await walletRepository.RemoveWalletObjectLink(
                    new WalletObjectId(walletId, objectType, objectId),
                    new WalletObjectId(walletId, linkType, linkId)))
                return Ok();
            else
                return WalletObjectNotFound();
        }

        private OnChainWalletObjectData ToModel(WalletObjectData data)
        {
            return new OnChainWalletObjectData()
            {
                Data = string.IsNullOrEmpty(data.Data) ? null : JsonParser.ParseObject(data.Data),
                Type = data.Type,
                Id = data.Id,
                Links = data.GetLinks().Select(linkData => ToModel(linkData)).ToArray()
            };
        }

        private OnChainWalletObjectData.OnChainWalletObjectLink ToModel((string type, string id, JObject? linkdata, JObject? objectdata) data)
        {
            return new OnChainWalletObjectData.OnChainWalletObjectLink()
            {
                LinkData = data.linkdata,
                ObjectData = data.objectdata,
                Type = data.type,
                Id = data.id,
            };
        }


        private async Task<WalletCreationPermissions> CanUseHotWallet()
        {
            return await authorizationService.CanUseHotWallet(PoliciesSettings, User);
        }

        private bool IsInvalidWalletRequest(string paymentMethodId, [MaybeNullWhen(true)] out BTCPayNetwork network,
            [MaybeNullWhen(true)] out DerivationSchemeSettings derivationScheme,
            [MaybeNullWhen(false)] out IActionResult actionResult)
        {
            derivationScheme = null;
            if (IsInvalidWalletRequest(paymentMethodId, out network, out actionResult))
                return true;

            derivationScheme = GetDerivationSchemeSettings(network.CryptoCode);
            if (derivationScheme?.AccountDerivation is null)
            {
                actionResult = this.CreateAPIError(503, "not-available",
                    $"{network.CryptoCode} doesn't have any derivation scheme set");
                return true;
            }

            actionResult = null;
            return false;
        }

        private bool IsInvalidWalletRequest(string paymentMethodId, [MaybeNullWhen(true)] out BTCPayNetwork network,
            [MaybeNullWhen(false)] out IActionResult actionResult)
        {
            if (!PaymentMethodId.TryParse(paymentMethodId, out var pmi)
                || !handlers.TryGetValue(pmi, out var handler)
                || handler is not IHasNetwork { Network: { WalletSupported: true } })
            {
                throw new JsonHttpException(this.CreateAPIError(404, "unknown-paymentMethodId",
                    "This payment method doesn't exists or doesn't offer wallet services"));
            }
            network = ((IHasNetwork)handler).Network;

            if (!btcPayWalletProvider.IsAvailable(network))
            {
                actionResult = this.CreateAPIError(503, "not-available",
                    $"{pmi} services are not currently available");
                return true;
            }
            actionResult = null;
            return false;
        }

        private DerivationSchemeSettings? GetDerivationSchemeSettings(string cryptoCode)
        {
            return Store.GetPaymentMethodConfig<DerivationSchemeSettings>(PaymentTypes.CHAIN.GetPaymentMethodId(cryptoCode), handlers);
        }

        private OnChainWalletTransactionData ToModel(WalletTransactionInfo? walletTransactionsInfoAsync,
            TransactionHistoryLine tx,
            BTCPayWallet wallet)
        {
            return new OnChainWalletTransactionData()
            {
                TransactionHash = tx.TransactionId,
                Comment = walletTransactionsInfoAsync?.Comment ?? string.Empty,
#pragma warning disable CS0612 // Type or member is obsolete
                Labels = walletTransactionsInfoAsync?.LegacyLabels ?? new Dictionary<string, LabelData>(),
#pragma warning restore CS0612 // Type or member is obsolete
                Amount = tx.BalanceChange.GetValue(wallet.Network),
                BlockHash = tx.BlockHash,
                BlockHeight = tx.Height,
                Confirmations = tx.Confirmations,
                Timestamp = tx.SeenAt,
                Status = tx.Confirmations > 0 ? TransactionStatus.Confirmed : TransactionStatus.Unconfirmed
            };
        }
    }
}
