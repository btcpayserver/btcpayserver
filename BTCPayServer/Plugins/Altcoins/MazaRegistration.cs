using System;
using BTCPayServer.Hosting;
using Microsoft.Extensions.DependencyInjection;
using NBitcoin;
using NBXplorer;

namespace BTCPayServer.Plugins.Altcoins;

public static class MazaRegistration
{
    public static BTCPayNetwork Register(IServiceCollection services, NBXplorerNetworkProvider provider)
    {
        if (provider.NetworkType != ChainName.Regtest)
            throw new InvalidOperationException("MAZA checkout is restricted to regtest.");
        var network = new BTCPayNetwork
        {
            CryptoCode = "MAZA",
            DisplayName = "MazaCoin (regtest)",
            NBXplorerNetwork = provider.GetFromCryptoCode("MAZA")
                ?? throw new InvalidOperationException("Missing MAZA NBXplorer client"),
            DefaultRateRules = Array.Empty<string>(),
            DefaultSettings = BTCPayDefaultSettings.GetDefaultSettings(provider.NetworkType),
            CryptoImagePath = "imlegacy/maza.svg",
            CoinType = new KeyPath("13'"),
            SupportLightning = false,
            ReadonlyWallet = true
        }.SetDefaultElectrumMapping(provider.NetworkType);
        services.AddBTCPayNetwork(network);
        return network;
    }
}
