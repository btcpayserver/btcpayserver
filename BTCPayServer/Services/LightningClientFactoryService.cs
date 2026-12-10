using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Security;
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

        // One client per TLS option value, so connections are pooled across LND clients sharing it.
        private readonly ConcurrentDictionary<string, HttpClient> _lndTlsClients = new();

        public LightningClientFactoryService(IHttpClientFactory httpClientFactory,
            IEnumerable<Func<HttpClient, ILightningConnectionStringHandler>> lightningConnectionStringHandlersFactories, IEnumerable<ILightningConnectionStringHandler> lightningConnectionStringHandlers)
        {
            _httpClientFactory = httpClientFactory;
            _lightningConnectionStringHandlersFactories = lightningConnectionStringHandlersFactories;
            _lightningConnectionStringHandlers = lightningConnectionStringHandlers;
        }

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
            // Unsafe connections are allowed for admin-saved configs, configs saved before that flag existed,
            // and the internal node. These get no SSRF protection, with or without custom TLS validation.
            if (!isOnion && allowUnsafe &&
                GetLndCertificateValidation(lightningConnectionString, out var key) is { } validation)
            {
                var tlsClient = _lndTlsClients.GetOrAdd(key, _ => CreateLndTlsClient(validation));
                return GetFactory(tlsClient, network).Create(lightningConnectionString);
            }

            var httpClient = (isOnion, allowUnsafe) switch
            {
                (true, _) => OnionNamedClient,
                (false, false) => SafeNamedClient,
                _ => NamedClient
            };

            return GetFactory(_httpClientFactory.CreateClient(httpClient), network).Create(lightningConnectionString);
        }

        /// <summary>
        /// BTCPayServer.Lightning ignores the LND options <c>certthumbprint</c>, <c>certfilepath</c> and
        /// <c>allowinsecure</c> and leaves certificate validation to the HttpClient it is given. This returns
        /// the validation those options ask for, or null when the connection string is not an LND one or sets
        /// none of them, in which case the platform's default validation applies.
        /// </summary>
        /// <remarks>
        /// Pinning compares the server certificate only, never another element of the chain: LND's
        /// self-signed tls.cert is public, so a chain that merely ends in it proves nothing about the server's key.
        /// </remarks>
        /// <exception cref="FormatException">One of the options has an invalid value.</exception>
        internal static RemoteCertificateValidationCallback GetLndCertificateValidation(string connectionString, out string key)
        {
            key = string.Empty;
            Dictionary<string, string> kv;
            string type;
            try
            {
                kv = LightningConnectionStringHelper.ExtractValues(connectionString, out type);
            }
            catch (FormatException)
            {
                // Not a key=value connection string (e.g. lndhub://...): leave it to the handlers.
                return null;
            }
            if (type is not ("lnd-rest" or "lnd-grpc"))
                return null;

            var insecure = false;
            if (kv.TryGetValue("allowinsecure", out var allowInsecure) && !bool.TryParse(allowInsecure, out insecure))
                throw new FormatException("The key 'allowinsecure' should be true or false");

            byte[] expected = null;
            if (kv.TryGetValue("certthumbprint", out var thumbprint))
            {
                try
                {
                    expected = Convert.FromHexString(thumbprint.Replace(":", string.Empty));
                }
                catch (FormatException)
                {
                    throw new FormatException("The key 'certthumbprint' has invalid format: it should be the SHA256 of the certificate");
                }
                if (expected.Length != SHA256.HashSizeInBytes)
                    throw new FormatException("The key 'certthumbprint' has invalid length: it should be the SHA256 of the certificate (32 bytes)");
            }

            kv.TryGetValue("certfilepath", out var certFilePath);
            if (expected is not null && certFilePath is not null)
                throw new FormatException("The key 'certfilepath' conflict with 'certthumbprint'");

            if (insecure)
            {
                key = "allowinsecure";
                return (_, _, _, _) => true;
            }
            if (expected is not null)
            {
                key = "certthumbprint:" + Convert.ToHexString(expected);
                return (_, certificate, _, _) => certificate is not null &&
                    CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificate.GetRawCertData()), expected);
            }
            if (certFilePath is not null)
            {
                // Read on every handshake so a renewed tls.cert is picked up without reconfiguration.
                key = "certfilepath:" + certFilePath;
                return (_, certificate, _, _) => certificate is not null && IsCertificateInPemFile(certificate, certFilePath);
            }
            return null;
        }

        private static bool IsCertificateInPemFile(X509Certificate certificate, string path)
        {
            var raw = certificate.GetRawCertData();
            var expected = new X509Certificate2Collection();
            try
            {
                expected.ImportFromPemFile(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
            {
                return false;
            }
            return expected.Any(c => c.RawData.AsSpan().SequenceEqual(raw));
        }

        private static HttpClient CreateLndTlsClient(RemoteCertificateValidationCallback validation) =>
            new(new SocketsHttpHandler
            {
                // Matches IHttpClientFactory's handler rotation, so DNS changes are picked up.
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                AllowAutoRedirect = false,
                UseCookies = false,
                SslOptions = new SslClientAuthenticationOptions { RemoteCertificateValidationCallback = validation }
            });
    }
}
