using System;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using NBitcoin;
using Xunit;

namespace BTCPayServer.Tests;

public class InvoiceStatusWebSocketTests(ITestOutputHelper helper) : UnitTestBase(helper)
{
    [Theory]
    [InlineData(WebSocketMessageType.Binary, true, 1024)]
    [InlineData(WebSocketMessageType.Text, false, 1)]
    [InlineData(WebSocketMessageType.Text, true, 0)]
    [Trait("Integration", "Integration")]
    public async Task RejectsClientData(WebSocketMessageType messageType, bool endOfMessage, int payloadSize)
    {
        using var tester = CreateServerTester();
        await tester.StartAsync();
        var account = tester.NewAccount();
        await account.GrantAccessAsync();
        account.RegisterDerivationScheme("BTC", ScriptPubKeyType.Segwit);
        var api = await account.CreateClient(Policies.Unrestricted);
        var invoice = await api.CreateInvoice(account.StoreId, new CreateInvoiceRequest
        {
            Amount = 0.01m,
            Currency = "BTC"
        });

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var socket = new ClientWebSocket();
        var uri = new UriBuilder(new Uri(tester.PayTester.ServerUri, $"i/{invoice.Id}/status/ws")) { Scheme = "ws" }.Uri;
        await socket.ConnectAsync(uri, cts.Token);
        await socket.SendAsync(new ArraySegment<byte>(new byte[payloadSize]), messageType, endOfMessage, cts.Token);

        // The server must abort even an unfinished message, without waiting to drain it.
        await Assert.ThrowsAsync<WebSocketException>(async () =>
            await socket.ReceiveAsync(new ArraySegment<byte>(new byte[1]), cts.Token));
    }
}
