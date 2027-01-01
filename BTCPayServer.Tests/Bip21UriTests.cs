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

    [Theory]
    [InlineData("AMOUNT=0.5&amount=0.6")]
    [InlineData("amount=0.5&amount=0.6")]
    [InlineData("Label=One&LABEL=Two")]
    [InlineData("message=One&Message=Two")]
    [InlineData("pop=abc&POP=def")]
    public void DuplicateSingletonKeysAreRejected(string query)
    {
        // Two amounts (or labels/messages/pop values) in one link are
        // ambiguous, whatever casing they use; never silently keep one.
        Assert.Throws<FormatException>(() =>
            Bip21Uri.Parse($"bitcoin:{Address}?{query}", Network.RegTest));
    }

    [Fact]
    public void FirstRepeatOfOtherKeysWins()
    {
        // BitcoinUrlBuilder stores parameters in a dictionary and rejects
        // duplicates, so repeated non-singleton keys must not reach it:
        // the first occurrence wins. Lower-casing also must not turn
        // case-distinct unknown keys (foo/FOO) into a rejected link.
        var address = Address;
        var uri = $"bitcoin:{address}?amount=0.5&lightning=lnbc1aaa&lightning=lnbc1bbb&foo=1&FOO=2";
        Assert.Equal(
            $"bitcoin:{address}?amount=0.5&lightning=lnbc1aaa&foo=1",
            Bip21Uri.NormalizeQueryKeys(uri));

        var parsed = Bip21Uri.Parse(uri, Network.RegTest);
        Assert.Equal(Money.Coins(0.5m), parsed.Amount);
        Assert.Equal("lnbc1aaa", parsed.UnknownParameters["lightning"]);
        Assert.Equal("1", parsed.UnknownParameters["foo"]);
    }

    [Fact]
    public void ScopedKeysAreNotSingletons()
    {
        var parsed = Bip21Uri.Parse($"bitcoin:{Address}?amount=0.5&BC-AMOUNT=0.6", Network.RegTest);
        Assert.Equal(Money.Coins(0.5m), parsed.Amount);
        Assert.Equal("0.6", parsed.UnknownParameters["bc-amount"]);
    }

    [Theory]
    [InlineData("amount=0.1&REQ-something=1")]
    [InlineData("amount=0.1&req-bc-something=1")]
    public void UnknownRequiredParameterIsRejected(string query)
    {
        Assert.Throws<FormatException>(() =>
            Bip21Uri.Parse($"bitcoin:{Address}?{query}", Network.RegTest));
    }

    [Fact]
    public void UriWithoutQueryIsUnchanged()
    {
        var uri = $"bitcoin:{Address}";
        Assert.Equal(uri, Bip21Uri.NormalizeQueryKeys(uri));
    }
}
