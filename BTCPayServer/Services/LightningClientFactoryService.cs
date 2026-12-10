using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using BTCPayServer.Lightning;

namespace BTCPayServer.Services
{
    public class LightningClientFactoryService
    {
        private readonly IHttpClientFactory _httpClientFactory;

        private readonly IEnumerable<Func<HttpClient, ILightningConnectionStringHandler>>
            _lightningConnectionStringHandlersFactories;

        private readonly IEnumerable<ILightningConnectionStringHandler> _lightningConnectionStringHandlers;

        public LightningClientFactoryService(IHttpClientFactory httpClientFactory,
            IEnumerable<Func<HttpClient, ILightningConnectionStringHandler>> lightningConnectionStringHandlersFactories, IEnumerable<ILightningConnectionStringHandler> lightningConnectionStringHandlers)
        {
            _httpClientFactory = httpClientFactory;
            _lightningConnectionStringHandlersFactories = lightningConnectionStringHandlersFactories;
            _lightningConnectionStringHandlers = lightningConnectionStringHandlers;
        }

        // One client per pinned certificate, so connections are reused like the named clients
        private readonly ConcurrentDictionary<string, HttpClient> _pinnedClients = new();

        private LightningClientFactory GetFactory(string namedClient, BTCPayNetwork network)
            => GetFactory(_httpClientFactory.CreateClient(namedClient), network);

        private LightningClientFactory GetFactory(HttpClient httpClient, BTCPayNetwork network)
        {
            return new LightningClientFactory(_lightningConnectionStringHandlersFactories
                .Select(handler => handler(httpClient)).Concat(_lightningConnectionStringHandlers)
                .ToArray(), network.NBitcoinNetwork);
        }

        public static string OnionNamedClient { get; set; } = "lightning.onion";
        public static string NamedClient { get; set; } = "lightning";
        public static string SafeNamedClient { get; set; } = "lightning.safe";

        public ILightningClient Create(string lightningConnectionString, BTCPayNetwork network)
            => Create(lightningConnectionString, network, true);

        public ILightningClient Create(string lightningConnectionString, BTCPayNetwork network, bool allowUnsafe)
        {
            ArgumentNullException.ThrowIfNull(lightningConnectionString);
            ArgumentNullException.ThrowIfNull(network);

            var isOnion = BTCPayServer.Extensions.TryGetLightningServer(lightningConnectionString, out var server) &&
                          server.IsOnion();
            var httpClient = (isOnion, allowUnsafe) switch
            {
                (true, _) => OnionNamedClient,
                (false, false) => SafeNamedClient,
                _ => NamedClient
            };

            // The Lightning library no longer applies certthumbprint, so LND certificate pinning is done on our handler
            if (!isOnion && allowUnsafe && TryGetLndCertificateThumbprint(lightningConnectionString, out var thumbprint))
                return GetFactory(GetPinnedClient(thumbprint), network).Create(lightningConnectionString);

            return GetFactory(httpClient, network).Create(lightningConnectionString);
        }

        private HttpClient GetPinnedClient(byte[] thumbprint)
            => _pinnedClients.GetOrAdd(Convert.ToHexString(thumbprint), _ => new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                ServerCertificateCustomValidationCallback = (_, _, chain, _) => IsPinnedCertificate(chain, thumbprint)
            }));

        internal static bool TryGetLndCertificateThumbprint(string lightningConnectionString, out byte[] thumbprint)
        {
            thumbprint = null;
            var values = BTCPayServer.Extensions.ExtractValues(lightningConnectionString);
            if (!values.TryGetValue("type", out var type) || type is not ("lnd-rest" or "lnd-grpc") ||
                !values.TryGetValue("certthumbprint", out var hex))
                return false;
            try
            {
                thumbprint = Convert.FromHexString(hex.Replace(":", string.Empty, StringComparison.Ordinal));
            }
            catch (FormatException)
            {
                throw new FormatException("The key 'certthumbprint' has invalid format: it should be the SHA256 of the certificate");
            }
            if (thumbprint.Length != 32)
                throw new FormatException("The key 'certthumbprint' has invalid length: it should be the SHA256 of the certificate (32 bytes)");
            return true;
        }

        // Same check the Lightning library made before 1.8: the SHA256 of the chain's last certificate
        internal static bool IsPinnedCertificate(X509Chain chain, byte[] thumbprint)
        {
            if (chain is null || chain.ChainElements.Count == 0)
                return false;
            var hash = SHA256.HashData(chain.ChainElements[^1].Certificate.RawData);
            return CryptographicOperations.FixedTimeEquals(hash, thumbprint);
        }
    }
}
