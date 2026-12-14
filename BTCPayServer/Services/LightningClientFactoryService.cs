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
                ServerCertificateCustomValidationCallback = (_, certificate, chain, _) => IsPinnedCertificate(certificate, chain, thumbprint)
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

        // certthumbprint is the SHA256 of the server certificate. For LND's usual self-signed certificate
        // that is also the chain's last certificate, which is what the Lightning library checked before 1.8,
        // so a thumbprint of the chain's last certificate is still accepted. That fallback only holds when
        // the chain is sound up to that certificate: an untrusted root is expected, any other error
        // (a broken signature, a partial chain, an expired certificate) means the server did not prove it.
        internal static bool IsPinnedCertificate(X509Certificate2 certificate, X509Chain chain, byte[] thumbprint)
        {
            if (certificate is not null && Matches(certificate, thumbprint))
                return true;
            return chain is not null && chain.ChainElements.Count > 0 && IsSoundUpToItsRoot(chain) &&
                   Matches(chain.ChainElements[^1].Certificate, thumbprint);
        }

        private static bool IsSoundUpToItsRoot(X509Chain chain)
        {
            foreach (var status in chain.ChainStatus)
            {
                if (status.Status is not (X509ChainStatusFlags.NoError or X509ChainStatusFlags.UntrustedRoot))
                    return false;
            }
            foreach (var element in chain.ChainElements)
            {
                foreach (var status in element.ChainElementStatus)
                {
                    if (status.Status is not (X509ChainStatusFlags.NoError or X509ChainStatusFlags.UntrustedRoot))
                        return false;
                }
            }
            return true;
        }

        private static bool Matches(X509Certificate2 certificate, byte[] thumbprint)
            => CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificate.RawData), thumbprint);
    }
}
