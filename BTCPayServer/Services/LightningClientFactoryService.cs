using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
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

        private LightningClientFactory GetFactory(string namedClient, BTCPayNetwork network)
        {
            var httpClient = _httpClientFactory.CreateClient(namedClient);
            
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

            var values = BTCPayServer.Extensions.ExtractValues(lightningConnectionString);
            Uri.TryCreate(values.GetValueOrDefault("server"), UriKind.Absolute, out var server);
            var isOnion = server.IsOnion();
            if (values.TryGetValue("certthumbprint", out var thumbprint))
            {
                if (!allowUnsafe)
                    throw new FormatException("The key 'certthumbprint' requires server administrator approval.");
                if (isOnion)
                    throw new FormatException("The key 'certthumbprint' is not supported for onion connections.");
                if (server?.Scheme != Uri.UriSchemeHttps)
                    throw new FormatException("The key 'certthumbprint' requires an HTTPS connection.");

                return GetFactory(PinnedHttpClientOptions.GetName(thumbprint), network).Create(lightningConnectionString);
            }

            var httpClient = (isOnion, allowUnsafe) switch
            {
                (true, _) => OnionNamedClient,
                (false, false) => SafeNamedClient,
                _ => NamedClient
            };

            return GetFactory(httpClient, network).Create(lightningConnectionString);
        }
    }
}
