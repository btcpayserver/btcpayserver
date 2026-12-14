using System;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace BTCPayServer.Services;

internal sealed class PinnedHttpClientOptions : IConfigureNamedOptions<HttpClientFactoryOptions>
{
    const string Prefix = "pinned.";

    public static string GetName(string thumbprint)
    {
        var hex = thumbprint.Replace(":", string.Empty);
        if (hex.Length != SHA256.HashSizeInBytes * 2 || !hex.All(Uri.IsHexDigit))
            throw new FormatException("The key 'certthumbprint' must be the SHA256 fingerprint of the server certificate (32 bytes in hex).");

        // TLS is checked on connection, not per request. Give each distinct pin its own pool.
        return Prefix + hex.ToUpperInvariant();
    }

    public void Configure(HttpClientFactoryOptions options) => Configure(Options.DefaultName, options);

    public void Configure(string name, HttpClientFactoryOptions options)
    {
        if (name?.StartsWith(Prefix, StringComparison.Ordinal) is not true)
            return;

        var thumbprint = name[Prefix.Length..];
        options.HttpMessageHandlerBuilderActions.Add(builder =>
        {
            var handler = (SocketsHttpHandler)builder.PrimaryHandler;
            handler.AllowAutoRedirect = false;
            handler.UseCookies = false;
            handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, _) =>
                certificate?.GetCertHashString(HashAlgorithmName.SHA256) == thumbprint;
        });
    }
}
