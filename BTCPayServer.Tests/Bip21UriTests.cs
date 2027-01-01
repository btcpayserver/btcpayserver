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
        // duplicates, so an exact repeat of a non-singleton key must not
        // reach it: the first occurrence wins. Keys this code does not
        // read are not renamed, though: case-distinct unknown keys
        // (foo/FOO) named two distinct parameters before normalization
        // existed, and they still do.
        var address = Address;
        var uri = $"bitcoin:{address}?amount=0.5&lightning=lnbc1aaa&lightning=lnbc1bbb&foo=1&FOO=2";
        Assert.Equal(
            $"bitcoin:{address}?amount=0.5&lightning=lnbc1aaa&foo=1&FOO=2",
            Bip21Uri.NormalizeQueryKeys(uri));

        var parsed = Bip21Uri.Parse(uri, Network.RegTest);
        Assert.Equal(Money.Coins(0.5m), parsed.Amount);
        Assert.Equal("lnbc1aaa", parsed.UnknownParameters["lightning"]);
        Assert.Equal("1", parsed.UnknownParameters["foo"]);
        Assert.Equal("2", parsed.UnknownParameters["FOO"]);
    }

    [Fact]
    public void PayoutKeyIsRecognizedInAnyCasing()
    {
        // The wallet send form reads the payout id out of
        // UnknownParameters by name (LoadFromBIP21 sets PayoutId from
        // it), so a single "payout" key is normalized like the other
        // singletons and its value keeps its casing.
        var address = Address;
        var parsed = Bip21Uri.Parse($"bitcoin:{address}?amount=0.5&PAYOUT=PayoutIdValue", Network.RegTest);
        Assert.Equal("PayoutIdValue", parsed.UnknownParameters["payout"]);
    }

    [Theory]
    [InlineData("payout=first&payout=second")]
    [InlineData("PAYOUT=first&payout=second")]
    [InlineData("payout=first&PAYOUT=second")]
    [InlineData("Payout=first&pAyOuT=second")]
    [InlineData("payout=same&PAYOUT=same")]
    public void DuplicatePayoutKeysAreRejected(string query)
    {
        // "payout" names the payout a send-form row settles, so two of
        // them are ambiguous in the same way two amounts are. Before
        // normalization "PAYOUT=first&payout=second" resolved to the
        // lower-case "second" and an exact repeat was rejected; after
        // lower-casing, silently keeping the first would point the row
        // at a different payout than the link used to. Reject instead,
        // through the same Parse call LoadFromBIP21 makes, so the form
        // shows its malformed-URI message and adds no row.
        Assert.Throws<FormatException>(() =>
            Bip21Uri.Parse($"bitcoin:{Address}?amount=0.5&{query}", Network.RegTest));
    }

    [Fact]
    public void ScopedKeysAreNotSingletons()
    {
        var parsed = Bip21Uri.Parse($"bitcoin:{Address}?amount=0.5&BC-AMOUNT=0.6", Network.RegTest);
        Assert.Equal(Money.Coins(0.5m), parsed.Amount);
        // Not a key this code reads, so it keeps its spelling.
        Assert.Equal("0.6", parsed.UnknownParameters["BC-AMOUNT"]);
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
