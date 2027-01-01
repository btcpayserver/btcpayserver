using System;
using BTCPayServer.Data;
using NBitcoin;
using Xunit;

namespace BTCPayServer.Tests;

public class Bip21UriTests
{
    private static string Address =>
        new Key().PubKey.GetAddress(ScriptPubKeyType.Segwit, Network.RegTest).ToString();

    [Fact]
    public void QueryKeysAreCaseInsensitive()
    {
        var parsed = Bip21Uri.Parse($"bitcoin:{Address}?AMOUNT=0.5&LABEL=Test&Message=Hi", Network.RegTest);
        Assert.Equal(Money.Coins(0.5m), parsed.Amount);
        Assert.Equal("Test", parsed.Label);
        Assert.Equal("Hi", parsed.Message);
    }

    [Fact]
    public void ValuesAndAddressAreNotLowerCased()
    {
        var uri = $"bitcoin:{Address}?label=MixedCaseValue";
        Assert.Equal(uri, Bip21Uri.NormalizeQueryKeys(uri));
    }

    [Fact]
    public void DuplicateKeysWithDifferentCasingKeepTheFirst()
    {
        var parsed = Bip21Uri.Parse($"bitcoin:{Address}?AMOUNT=0.5&amount=0.6", Network.RegTest);
        Assert.Equal(Money.Coins(0.5m), parsed.Amount);
    }

    [Fact]
    public void UnknownRequiredParameterIsRejected()
    {
        Assert.Throws<FormatException>(() =>
            Bip21Uri.Parse($"bitcoin:{Address}?amount=0.1&REQ-something=1", Network.RegTest));
    }

    [Fact]
    public void UriWithoutQueryIsUnchanged()
    {
        var uri = $"bitcoin:{Address}";
        Assert.Equal(uri, Bip21Uri.NormalizeQueryKeys(uri));
    }
}
