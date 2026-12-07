using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using BTCPayServer.Lightning;
using BTCPayServer.Lightning.CLightning;
using BTCPayServer.Payments.Lightning;
using BTCPayServer.Tests.Lnd;
using BTCPayServer.Tests.Logging;
using Microsoft.Extensions.Logging;
using NBitcoin;
using NBitcoin.RPC;
using NBitpayClient;
using NBXplorer;
using System.Threading;
using BTCPayServer.Events;
using BTCPayServer.Hosting;
using BTCPayServer.Services;
using Xunit;

namespace BTCPayServer.Tests
{
    public class ServerTester : IDisposable, IAsyncDisposable
    {
        public const string DefaultConnectionString = "User ID=postgres;Include Error Detail=true;Host=127.0.0.1;Port=39372;Database=btcpayserver";
        public (string Hostname, int SmtpPort, int HttpPort) MailPitSettings { get; set; }
        public List<IDisposable> Resources = new List<IDisposable>();
        readonly string _Directory;
        readonly CancellationTokenSource _lifetimeCancellation;
        readonly TaskCompletionSource _disposeCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        static readonly Lazy<int> SharedDatabasePort = new(Utils.FreeTcpPort);
        int _disposed;

        public CancellationToken LifetimeToken => _lifetimeCancellation.Token;

        public ILoggerProvider LoggerProvider { get; }

        internal ILog TestLogs;
        public ServerTester(string scope, bool newDb, ILog testLogs, ILoggerProvider loggerProvider,
            BTCPayNetworkProvider networkProvider)
            : this(scope, newDb, testLogs, loggerProvider, networkProvider, CancellationToken.None,
                Timeout.InfiniteTimeSpan)
        {
        }

        public ServerTester(string scope, bool newDb, ILog testLogs, ILoggerProvider loggerProvider,
            BTCPayNetworkProvider networkProvider, CancellationToken cancellationToken, TimeSpan timeout)
        {
            _lifetimeCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _lifetimeCancellation.CancelAfter(timeout);
            Scope = scope;
            LoggerProvider = loggerProvider;
            this.TestLogs = testLogs;
            _Directory = scope;
            if (Directory.Exists(_Directory))
                Utils.DeleteDirectory(_Directory);
            if (!Directory.Exists(_Directory))
                Directory.CreateDirectory(_Directory);

            MailPitSettings = (
                GetEnvironment("TESTS_MAILPIT_HOST", "127.0.0.1"),
                int.Parse(GetEnvironment("TESTS_MAILPIT_SMTP", "34219")),
                int.Parse(GetEnvironment("TESTS_MAILPIT_HTTP", "34218")));
            TestLogs.LogInformation($"MailPit settings: http://{MailPitSettings.Hostname}:{MailPitSettings.HttpPort} (SMTP: {MailPitSettings.SmtpPort})");
            _NetworkProvider = networkProvider;
            var noDefaultNode = bool.Parse(GetEnvironment("BTCPAY_NODEFAULTCHAIN", "false"));
            if (!noDefaultNode)
            {
                ExplorerNode = new RPCClient(RPCCredentialString.Parse(GetEnvironment("TESTS_BTCRPCCONNECTION", "server=http://127.0.0.1:43782;ceiwHEbqWI83:DwubwWsoo3")), NetworkProvider.GetNetwork<BTCPayNetwork>("BTC").NBitcoinNetwork);
                ExplorerNode.ScanRPCCapabilities();

                ExplorerClient = new ExplorerClient(NetworkProvider.GetNetwork<BTCPayNetwork>("BTC").NBXplorerNetwork, new Uri(GetEnvironment("TESTS_BTCNBXPLORERURL", "http://127.0.0.1:32838/")));
            }

            PayTester = new BTCPayServerTester(TestLogs, LoggerProvider, Path.Combine(_Directory, "pay"), LifetimeToken)
            {
                NBXplorerUri = !noDefaultNode ? ExplorerClient.Address : null,
                // TODO: The fact that we use same conn string as development database can cause huge problems with tests
                // since in dev we already can have some users / stores registered, while on CI database is being initalized
                // for the first time and first registered user gets admin status by default
                Postgres = GetEnvironment("TESTS_POSTGRES", DefaultConnectionString),
                ExplorerPostgres = !noDefaultNode ? GetEnvironment("TESTS_EXPLORER_POSTGRES", "User ID=postgres;Include Error Detail=true;Host=127.0.0.1;Port=39372;Database=nbxplorer") : null,
                // Stores send their emails to Mailpit.
                SSRFExceptions = $"{MailPitSettings.Hostname}:{MailPitSettings.SmtpPort}"
            };
            if (newDb)
            {
                var r = RandomUtils.GetUInt32();
                PayTester.Postgres = PayTester.Postgres.Replace("btcpayserver", $"btcpayserver{r}");
                TestLogs.LogInformation($"Database used: btcpayserver{r}");
            }
            var port = newDb ? Utils.FreeTcpPort() : SharedDatabasePort.Value;
            PayTester.Port = int.Parse(GetEnvironment("TESTS_PORT", port.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
            PayTester.HostName = GetEnvironment("TESTS_HOSTNAME", "127.0.0.1");
            PayTester.InContainer = bool.Parse(GetEnvironment("TESTS_INCONTAINER", "false"));

            PayTester.SocksEndpoint = GetEnvironment("TESTS_SOCKSENDPOINT", "localhost:9050");
        }

        /// <summary>
        /// Isolate plugin files and pending changes from the default plugin directory. Call before starting the server.
        /// </summary>
        public ServerTester UseTestSpecificPluginDirectory()
        {
            PayTester.PluginDir = Path.GetFullPath(Path.Combine(PayTester._Directory, "Plugins"));
            Directory.CreateDirectory(PayTester.PluginDir);
            return this;
        }

        public async Task RestartMigration()
        {
            var settings = PayTester.GetService<SettingsRepository>();
            await settings.UpdateSetting<MigrationSettings>(new MigrationSettings());
            await PayTester.RestartStartupTask<MigrationStartupTask>();
        }

        public string Scope { get; set; }

        public void ActivateLTC()
        {
            LTCExplorerNode = new RPCClient(RPCCredentialString.Parse(GetEnvironment("TESTS_LTCRPCCONNECTION", "server=http://127.0.0.1:43783;ceiwHEbqWI83:DwubwWsoo3")), NetworkProvider.GetNetwork<BTCPayNetwork>("LTC").NBitcoinNetwork);
            LTCExplorerClient = new ExplorerClient(NetworkProvider.GetNetwork<BTCPayNetwork>("LTC").NBXplorerNetwork, new Uri(GetEnvironment("TESTS_LTCNBXPLORERURL", "http://127.0.0.1:32838/")));
            PayTester.Chains.Add("LTC");
            PayTester.LTCNBXplorerUri = LTCExplorerClient.Address;
        }
        public void ActivateLBTC()
        {
            LBTCExplorerNode = new RPCClient(RPCCredentialString.Parse(GetEnvironment("TESTS_LBTCRPCCONNECTION", "server=http://127.0.0.1:19332;liquid:liquid")), NetworkProvider.GetNetwork<BTCPayNetwork>("LBTC").NBitcoinNetwork);
            LBTCExplorerClient = new ExplorerClient(NetworkProvider.GetNetwork<BTCPayNetwork>("LBTC").NBXplorerNetwork, new Uri(GetEnvironment("TESTS_LBTCNBXPLORERURL", "http://127.0.0.1:32838/")));
            PayTester.Chains.Add("LBTC");
            PayTester.LBTCNBXplorerUri = LBTCExplorerClient.Address;
        }

        public void ActivateLightning()
        {
            ActivateLightning(LightningTestImplementation.CoreLightning);
        }
        public void ActivateLightning(LightningTestImplementation internalNode)
        {
            var btc = NetworkProvider.GetNetwork<BTCPayNetwork>("BTC").NBitcoinNetwork;
            var factory = new LightningClientFactory(btc);
            CustomerLightningD = factory.Create(GetEnvironment("TEST_CUSTOMERLIGHTNINGD", "type=clightning;server=tcp://127.0.0.1:30992/"));
            MerchantLightningD = factory.Create(GetEnvironment("TEST_MERCHANTLIGHTNINGD", "type=clightning;server=tcp://127.0.0.1:30993/"));
            MerchantLnd = new LndMockTester(this, "TEST_MERCHANTLND", "http://lnd:lnd@127.0.0.1:35531/", "merchant_lnd", btc);
            PayTester.UseLightning = true;
            PayTester.IntegratedLightning = GetLightningConnectionString(internalNode, true);
        }
        public string GetLightningConnectionString(LightningTestImplementation connectionType, bool isMerchant)
        {
            string connectionString = null;
            if (connectionType is LightningTestImplementation.Internal)
                return LightningPaymentMethodConfig.InternalNode;
            if (connectionType == LightningTestImplementation.CoreLightning)
            {
                if (isMerchant)
                    connectionString = "type=clightning;server=" +
                                       ((CLightningClient)MerchantLightningD).Address.AbsoluteUri;
                else
                    connectionString = "type=clightning;server=" +
                                   ((CLightningClient)CustomerLightningD).Address.AbsoluteUri;
            }
            else if (connectionType == LightningTestImplementation.LND)
            {
                if (isMerchant)
                    connectionString = $"type=lnd-rest;server={MerchantLnd.Swagger.BaseUrl}";
                else
                    throw new NotSupportedException();
            }
            else
                throw new NotSupportedException(connectionType.ToString());
            return connectionString;
        }

        public bool Dockerized
        {
            get; set;
        }

        public Task StartAsync()
        {
            return PayTester.StartAsync();
        }

        /// <summary>
        /// Connect a customer LN node to the merchant LN node
        /// </summary>
        /// <returns></returns>
        public async Task EnsureChannelsSetup()
        {
            TestLogs.LogInformation("Connecting channels");
            BTCPayServer.Lightning.Tests.ConnectChannels.Logs = LoggerProvider.CreateLogger("Connect channels");
            await BTCPayServer.Lightning.Tests.ConnectChannels.ConnectAll(ExplorerNode, GetLightningSenderClients(), GetLightningDestClients()).ConfigureAwait(false);
            TestLogs.LogInformation("Channels connected");
        }

        private IEnumerable<ILightningClient> GetLightningSenderClients()
        {
            yield return CustomerLightningD;
        }

        private IEnumerable<ILightningClient> GetLightningDestClients()
        {
            yield return MerchantLightningD;
            yield return MerchantLnd.Client;
        }

        public void SendLightningPayment(Invoice invoice)
        {
            SendLightningPaymentAsync(invoice).GetAwaiter().GetResult();
        }

        public async Task<PayResponse> SendLightningPaymentAsync(Invoice invoice)
        {
            var bolt11 = invoice.CryptoInfo.Where(o => o.PaymentUrls?.BOLT11 != null).First().PaymentUrls.BOLT11;
            bolt11 = bolt11.Replace("lightning:", "", StringComparison.OrdinalIgnoreCase);
            return await CustomerLightningD.Pay(bolt11);
        }

        public async Task AssertLightningPaymentFails(string bolt11)
        {
            bolt11 = bolt11.Replace("lightning:", "", StringComparison.OrdinalIgnoreCase);
            var res = await CustomerLightningD.Pay(bolt11);
            if (res.Result == PayResult.Unknown)
            {
                // xpay can report the rejection before listpays records the final failure.
                // Observe the existing payment rather than trying to pay the invoice again.
                var paymentHash = BOLT11PaymentRequest.Parse(bolt11, ExplorerNode.Network).PaymentHash.ToString();
                await TestUtils.EventuallyAsync(async () =>
                {
                    var payment = await CustomerLightningD.GetPayment(paymentHash);
                    Assert.NotNull(payment);
                    Assert.Equal(LightningPaymentStatus.Failed, payment.Status);
                }, 5000);
            }
            else
            {
                Assert.Equal(PayResult.Error, res.Result);
            }
        }

        public async Task<T> WaitForEvent<T>(Func<Task> action, Func<T, bool> correctEvent = null)
        {
            var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await using var register = cts.Token.Register(() => tcs.TrySetCanceled());
            var sub = PayTester.GetService<EventAggregator>().SubscribeAny<T>(evt =>
            {
                if (correctEvent is null)
                    tcs.TrySetResult(evt);
                else if (correctEvent(evt))
                {
                    tcs.TrySetResult(evt);
                }
            });
            if (action != null)
                await action.Invoke();
            var result = await tcs.Task;
            sub.Dispose();
            return result;
        }

        public ILightningClient CustomerLightningD { get; set; }

        public ILightningClient MerchantLightningD { get; private set; }
        public LndMockTester MerchantLnd { get; set; }

        internal string GetEnvironment(string variable, string defaultValue)
        {
            var var = Environment.GetEnvironmentVariable(variable);
            return String.IsNullOrEmpty(var) ? defaultValue : var;
        }

        public TestAccount NewAccount()
        {
            return new TestAccount(this);
        }
        BTCPayNetworkProvider _NetworkProvider;
        public BTCPayNetworkProvider NetworkProvider
        {
            get
            {
                return PayTester?.Networks ?? _NetworkProvider;
            }
        }
        public RPCClient ExplorerNode
        {
            get; set;
        }

        public RPCClient LTCExplorerNode
        {
            get; set;
        }

        public RPCClient LBTCExplorerNode { get; set; }
        public ExplorerClient LTCExplorerClient { get; set; }
        public ExplorerClient LBTCExplorerClient { get; set; }

        public ExplorerClient ExplorerClient
        {
            get; set;
        }

        public BTCPayServerTester PayTester
        {
            get; set;
        }

        public List<string> Stores { get; internal set; } = new List<string>();
        public bool DeleteStore { get; set; } = true;
        public BTCPayNetworkBase DefaultNetwork => NetworkProvider.DefaultNetwork;

        public void Dispose()
        {
            DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                _ = DisposeCoreAsync();
            await _disposeCompletion.Task.ConfigureAwait(false);
        }

        async Task DisposeCoreAsync()
        {
            try
            {
                try
                {
                    foreach (var r in this.Resources)
                        r.Dispose();
                    TestLogs.LogInformation("Disposing the BTCPayTester...");
                    if (DeleteStore && !LifetimeToken.IsCancellationRequested)
                    {
                        foreach (var store in Stores)
                        {
                            Xunit.Assert.True(await PayTester.StoreRepository.DeleteStore(store).ConfigureAwait(false));
                        }
                    }
                }
                finally
                {
                    try
                    {
                        if (PayTester is not null)
                        {
                            await PayTester.DisposeAsync().ConfigureAwait(false);
                        }
                    }
                    finally
                    {
                        _lifetimeCancellation.Dispose();
                    }
                }
                TestLogs.LogInformation("BTCPayTester disposed");
                _disposeCompletion.TrySetResult();
            }
            catch (Exception ex)
            {
                _disposeCompletion.TrySetException(ex);
            }
        }

        public RPCClient GetExplorerNode(string cryptoCode) =>
            cryptoCode == "BTC" ? ExplorerNode :
            cryptoCode == "LTC" ? LTCExplorerNode :
            throw new NotSupportedException();

        public BTCPayNetwork GetNetwork(string cryptoCode)
            => cryptoCode == "BTC" ? NetworkProvider.GetNetwork<BTCPayNetwork>("BTC") :
                cryptoCode == "LTC" ? NetworkProvider.GetNetwork<BTCPayNetwork>("LTC") :
                cryptoCode == "LBTC" ? NetworkProvider.GetNetwork<BTCPayNetwork>("LBTC") :
                throw new NotSupportedException();

        public async Task<MailPitClient.Message> AssertHasEmail(EmailSentEvent sent)
        {
            var mailPitClient = GetMailPitClient();
            return await mailPitClient.GetMessage(sent.ServerResponse.Split(' ').Last());
        }

        public async Task<MailPitClient.Message> AssertHasEmail(Func<Task> action)
        {
            var sent = await WaitForEvent<EmailSentEvent>(action);
            return await AssertHasEmail(sent);
        }

        public MailPitClient GetMailPitClient()
        {
            var http = PayTester.GetService<IHttpClientFactory>().CreateClient("MAIL_PIT");
            http.BaseAddress = new Uri($"http://{MailPitSettings.Hostname}:{MailPitSettings.HttpPort}");
            var mailPitClient = new MailPitClient(http);
            return mailPitClient;
        }

        public async Task InstallHostCommands()
        {
            if (OperatingSystem.IsWindows())
            {
                var btcpayHostCmd = Path.Combine(_Directory, "btcpay-host.cmd");
                await File.WriteAllTextAsync(btcpayHostCmd, """
                    @echo off
                    if "%~1" == "env" (
                        echo {"deploymentType":"tests","commands":["showauthorizedkeys","setauthorizedkeys"]}
                        exit /b 0
                    )
                    if "%~1" == "showauthorizedkeys" (
                        powershell -NoProfile -Command "if (Test-Path '%~dp0authorized_keys') { Get-Content -Raw '%~dp0authorized_keys' | ConvertTo-Json -Compress } else { '' | ConvertTo-Json -Compress }"
                        exit /b 0
                    )
                    if "%~1" == "setauthorizedkeys" (
                        <nul set /p="%~2" > "%~dp0authorized_keys"
                        exit /b 0
                    )
                    echo Unsupported host command: %~1 1>&2
                    exit /b 1
                    """);
                PayTester.btcpayHostExecutable = btcpayHostCmd;
            }
            else
            {
                var btcpayHost = Path.Combine(_Directory, "btcpay-host");
                await File.WriteAllTextAsync(btcpayHost, """
                    #!/usr/bin/env bash
                    set -euo pipefail

                    authorized_keys_file="$(dirname "$0")/authorized_keys"

                    case "$1" in
                        env)
                            printf '{"deploymentType":"tests","commands":["showauthorizedkeys","setauthorizedkeys"]}\n'
                            ;;
                        showauthorizedkeys)
                            value="$(cat "$authorized_keys_file" 2>/dev/null || true)"
                            value="${value//\\/\\\\}"
                            value="${value//\"/\\\"}"
                            value="${value//$'\n'/\\n}"
                            printf '"%s"\n' "$value"
                            ;;
                        setauthorizedkeys)
                            printf '%s' "$2" > "$authorized_keys_file"
                            ;;
                        *)
                            echo "Unsupported host command: $1" >&2
                            exit 1
                            ;;
                    esac
                    """);
                File.SetUnixFileMode(btcpayHost, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                PayTester.btcpayHostExecutable = btcpayHost;
            }
        }
    }
}
