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

        Assert.True(LightningClientFactoryService.IsPinnedCertificate(certificate, chain, pinned));
        Assert.False(LightningClientFactoryService.IsPinnedCertificate(otherCertificate, otherChain, pinned));
        Assert.False(LightningClientFactoryService.IsPinnedCertificate(null, null, pinned));
    }

    [Fact]
    public void AcceptsTheServerCertificateOfACaIssuedChain()
    {
        using var root = CreateCertificateAuthority("ca");
        using var server = CreateIssuedCertificate(root, "lnd");
        using var otherServer = CreateIssuedCertificate(root, "lnd");
        using var chain = BuildChain(server, root);
        using var otherChain = BuildChain(otherServer, root);
        Assert.Equal(2, chain.ChainElements.Count);

        // The thumbprint of the server certificate itself, as the setup page asks for
        var pinnedServer = SHA256.HashData(server.RawData);
        Assert.True(LightningClientFactoryService.IsPinnedCertificate(server, chain, pinnedServer));
        Assert.False(LightningClientFactoryService.IsPinnedCertificate(otherServer, otherChain, pinnedServer));

        // A thumbprint of the chain's last certificate, as the Lightning library checked before 1.8, still works
        var pinnedRoot = SHA256.HashData(root.RawData);
        Assert.True(LightningClientFactoryService.IsPinnedCertificate(server, chain, pinnedRoot));
    }

    [Fact]
    public void RejectsARootPinWhenTheServerCertificateIsNotSignedByThatRoot()
    {
        using var root = CreateCertificateAuthority("ca");
        // Someone holding only the public root: same issuer name, their own key
        using var impostor = CreateCertificateAuthority("ca");
        using var forged = CreateIssuedCertificate(impostor, "lnd");
        using var chain = BuildChain(forged, root);

        // The chain still ends at the pinned root, but reports that the server certificate's signature is invalid
        Assert.Equal(root.RawData, chain.ChainElements[^1].Certificate.RawData);
        Assert.Contains(chain.ChainStatus, s => s.Status != X509ChainStatusFlags.UntrustedRoot && s.Status != X509ChainStatusFlags.NoError);

        var pinnedRoot = SHA256.HashData(root.RawData);
        Assert.False(LightningClientFactoryService.IsPinnedCertificate(forged, chain, pinnedRoot));
    }

    [Fact]
    public void AcceptsARootPinOnAnUntrustedChain()
    {
        // As in a real handshake, where LND's own CA is not in the system store
        using var root = CreateCertificateAuthority("ca");
        using var server = CreateIssuedCertificate(root, "lnd");
        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.ExtraStore.Add(root);
        chain.Build(server);
        Assert.Equal(root.RawData, chain.ChainElements[^1].Certificate.RawData);
        Assert.All(chain.ChainStatus, s => Assert.Equal(X509ChainStatusFlags.UntrustedRoot, s.Status));

        Assert.True(LightningClientFactoryService.IsPinnedCertificate(server, chain, SHA256.HashData(root.RawData)));
    }

    private static X509Certificate2 CreateSelfSignedCertificate(string subject)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={subject}", key, HashAlgorithmName.SHA256);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
    }

    private static X509Certificate2 CreateCertificateAuthority(string subject)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={subject}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
    }

    private static X509Certificate2 CreateIssuedCertificate(X509Certificate2 issuer, string subject)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={subject}", key, HashAlgorithmName.SHA256);
        using var issued = request.Create(issuer, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddHours(12),
            RandomNumberGenerator.GetBytes(8));
        return issued.CopyWithPrivateKey(key);
    }

    private static X509Chain BuildChain(X509Certificate2 certificate, X509Certificate2 trustedRoot = null)
    {
        var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        if (trustedRoot is not null)
        {
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(trustedRoot);
        }
        // A self-signed certificate builds an untrusted chain that still holds it
        chain.Build(certificate);
        return chain;
    }
}
