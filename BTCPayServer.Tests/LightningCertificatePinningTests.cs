using System;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using BTCPayServer.Services;
using Xunit;

namespace BTCPayServer.Tests;

[Trait("Fast", "Fast")]
public class LightningCertificatePinningTests
{
    [Theory]
    [InlineData("type=lnd-rest;server=https://10.0.0.5:8080/;macaroon=ab;certthumbprint=")]
    [InlineData("type=lnd-grpc;server=https://10.0.0.5:10009/;macaroon=ab;certthumbprint=")]
    public void ReadsLndCertificateThumbprint(string prefix)
    {
        var thumbprint = RandomNumberGenerator.GetBytes(32);
        var hex = Convert.ToHexString(thumbprint);
        var withColons = string.Join(':', hex.Chunk(2).Select(c => new string(c)));

        Assert.True(LightningClientFactoryService.TryGetLndCertificateThumbprint(prefix + hex, out var parsed));
        Assert.Equal(thumbprint, parsed);
        Assert.True(LightningClientFactoryService.TryGetLndCertificateThumbprint(prefix + withColons.ToLowerInvariant(), out parsed));
        Assert.Equal(thumbprint, parsed);
    }

    [Theory]
    [InlineData("type=lnd-rest;server=https://10.0.0.5:8080/;macaroon=ab")]
    [InlineData("type=clightning;server=tcp://10.0.0.5:9835;certthumbprint=0011")]
    [InlineData("type=lndhub;server=https://user:pass@lndhub.example.com;certthumbprint=0011")]
    public void IgnoresConnectionStringsWithoutAnLndThumbprint(string connectionString)
    {
        Assert.False(LightningClientFactoryService.TryGetLndCertificateThumbprint(connectionString, out var parsed));
        Assert.Null(parsed);
    }

    [Theory]
    [InlineData("0011")]
    [InlineData("not-hex")]
    public void RejectsMalformedThumbprints(string thumbprint)
    {
        Assert.Throws<FormatException>(() => LightningClientFactoryService.TryGetLndCertificateThumbprint(
            $"type=lnd-rest;server=https://10.0.0.5:8080/;macaroon=ab;certthumbprint={thumbprint}", out _));
    }

    [Fact]
    public void AcceptsOnlyThePinnedSelfSignedCertificate()
    {
        using var certificate = CreateSelfSignedCertificate("lnd");
        using var otherCertificate = CreateSelfSignedCertificate("lnd");
        using var chain = BuildChain(certificate);
        using var otherChain = BuildChain(otherCertificate);
        var pinned = SHA256.HashData(certificate.RawData);

        Assert.True(LightningClientFactoryService.IsPinnedCertificate(chain, pinned));
        Assert.False(LightningClientFactoryService.IsPinnedCertificate(otherChain, pinned));
        Assert.False(LightningClientFactoryService.IsPinnedCertificate(null, pinned));
    }

    private static X509Certificate2 CreateSelfSignedCertificate(string subject)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={subject}", key, HashAlgorithmName.SHA256);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
    }

    private static X509Chain BuildChain(X509Certificate2 certificate)
    {
        var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        // The certificate is self-signed, so the chain is not trusted but still holds it
        chain.Build(certificate);
        return chain;
    }
}
