using System;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BTCPayServer.Tests
{
    public class FakeServer : IDisposable
    {
        IHost host;
        readonly SemaphoreSlim semaphore = new(0);
        readonly CancellationTokenSource cts = new CancellationTokenSource();

        readonly Channel<HttpContext> _channel = Channel.CreateUnbounded<HttpContext>();
        public async Task Start(X509Certificate2 certificate = null)
        {
            host = Host.CreateDefaultBuilder()
                .ConfigureLogging(p => p.ClearProviders())
                .ConfigureWebHostDefaults(webBuilder =>
                {
                    webBuilder
                        .UseKestrel()
                        .UseUrls($"{(certificate is null ? "http" : "https")}://127.0.0.1:0")
                        .ConfigureKestrel(options => options.ConfigureHttpsDefaults(https => https.ServerCertificate = certificate))
                        .Configure(app =>
                        {
                            app.Run(async ctx =>
                            {
                                await _channel.Writer.WriteAsync(ctx);
                                await semaphore.WaitAsync(cts.Token);
                            });
                        });
                })
                .Build();
            await host.StartAsync();
            var port = new Uri(host.GetServerFeatures<IServerAddressesFeature>().Addresses.First(), UriKind.Absolute)
                .Port;
            ServerUri = new Uri($"{(certificate is null ? "http" : "https")}://127.0.0.1:{port}/");
        }

        public Uri ServerUri { get; set; }

        public void Done()
        {
            semaphore.Release();
        }

        public async Task Stop()
        {
            await host.StopAsync();
        }
        public void Dispose()
        {
            cts.Dispose();
            host?.Dispose();
            semaphore.Dispose();
        }

        public async Task<HttpContext> GetNextRequest(CancellationToken cancellationToken = default)
        {
            return await _channel.Reader.ReadAsync(cancellationToken);
        }
    }
}
