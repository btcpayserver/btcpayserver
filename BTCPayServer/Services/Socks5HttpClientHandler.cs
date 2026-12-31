using System;
using System.Net;
using System.Net.Http;
using BTCPayServer.Configuration;

namespace BTCPayServer.Services
{
    internal sealed class OnionUrlNotSupportedException()
        : NotSupportedException("This server does not support .onion URLs because no SOCKS endpoint is configured.");

    public class Socks5HttpClientHandler : HttpClientHandler
    {
        public Socks5HttpClientHandler(BTCPayServerOptions opts)
        {
            AllowAutoRedirect = false;
            UseCookies = false;
            if (opts.SocksEndpoint is IPEndPoint endpoint)
            {
                this.Proxy = new WebProxy($"socks5://{endpoint.Address}:{endpoint.Port}");
            }
            else if (opts.SocksEndpoint is DnsEndPoint endpoint2)
            {
                this.Proxy = new WebProxy($"socks5://{endpoint2.Host}:{endpoint2.Port}");
            }
            else
            {
                throw new OnionUrlNotSupportedException();
            }
        }
    }
}
