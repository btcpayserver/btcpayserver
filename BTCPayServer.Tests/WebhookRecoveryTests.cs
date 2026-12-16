using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Client.Models;
using BTCPayServer.Data;
using BTCPayServer.Plugins.Webhooks;
using BTCPayServer.Services.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using Xunit;
using WebhookDeliveryData = BTCPayServer.Data.WebhookDeliveryData;

namespace BTCPayServer.Tests;

public class WebhookRecoveryTests(ITestOutputHelper log) : UnitTestBase(log)
{
    [Fact]
    [Trait("Integration", "Integration")]
    public async Task RestartResumesRetryBeforeQueuedDelivery()
    {
        var db = CreateDBTester();
        await db.MigrateAsync();
        var (stores, id) = await CreateWebhook(db);
        var factory = db.CreateContextFactory();
        using var receiver = new Receiver();
        WebhookSender Sender() => new(stores, receiver, factory, NullLogger<WebhookSender>.Instance);
        var first = Sender();
        await first.StartAsync(CancellationToken.None);
        foreach (var type in new[] { "InvoiceCreated", "InvoiceSettled" })
        {
            var delivery = WebhookDeliveryData.Create(id);
            var evt = new WebhookEvent
            {
                WebhookId = id,
                DeliveryId = delivery.Id,
                OriginalDeliveryId = delivery.Id,
                Type = type,
                Timestamp = delivery.Timestamp
            };
            delivery.SetBlob(new WebhookDeliveryBlob { Request = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(evt, WebhookSender.DefaultSerializerSettings)) });
            await stores.AddWebhookDelivery(delivery);
            Assert.NotNull(await first.Redeliver(delivery.Id));
        }
        await TestUtils.EventuallyAsync(async () =>
            Assert.Equal(3, (await stores.GetWebhookDeliveries("store", id, null)).Length));
        await first.StopAsync(CancellationToken.None);
        Assert.Equal(["InvoiceCreated"], receiver.Events.ToArray());
        receiver.Healthy = true;
        var restarted = Sender();
        await restarted.StartAsync(CancellationToken.None);
        try
        {
            await receiver.Settled.Task.WaitAsync(TimeSpan.FromSeconds(25));
            await TestUtils.EventuallyAsync(async () =>
                Assert.Equal(5, (await stores.GetWebhookDeliveries("store", id, null)).Length));
            Assert.Equal(["InvoiceCreated", "InvoiceCreated", "InvoiceSettled"], receiver.Events.ToArray());
        }
        finally
        {
            await restarted.StopAsync(CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Integration", "Integration")]
    public async Task UpgradePreservesWebhookAndInterruptedFirstAttempt(bool active)
    {
        var db = CreateDBTester();
        await db.MigrateUntil("20261216064028_PendingWebhookDeliveries");
        var (stores, id) = await CreateWebhook(db);
        await db.CompleteMigrations();
        using var receiver = new Receiver { Block = true };
        WebhookSender Sender() => new(stores, receiver, db.CreateContextFactory(), NullLogger<WebhookSender>.Instance);
        var first = Sender();
        await first.StartAsync(CancellationToken.None);
        var delivery = WebhookDeliveryData.Create(id);
        var evt = new WebhookEvent
        {
            WebhookId = id,
            DeliveryId = delivery.Id,
            OriginalDeliveryId = delivery.Id,
            Timestamp = delivery.Timestamp,
            Type = "InvoiceSettled"
        };
        await first.EnqueueDelivery(new(id, evt, delivery, (await stores.GetWebhook(id)).GetBlob()));
        await receiver.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await first.StopAsync(CancellationToken.None);
        Assert.Empty(await stores.GetWebhookDeliveries("store", id, null));

        if (!active)
        {
            var settings = (await stores.GetWebhook(id)).GetBlob();
            settings.Active = false;
            await stores.UpdateWebhook("store", id, settings);
        }
        receiver.Block = false;
        receiver.Healthy = true;
        var restarted = Sender();
        await restarted.StartAsync(CancellationToken.None);
        try
        {
            await TestUtils.EventuallyAsync(async () =>
            {
                await using var ctx = db.CreateContext();
                Assert.False(await ctx.PendingWebhookDeliveries.AnyAsync());
            });
            var deliveries = await stores.GetWebhookDeliveries("store", id, null);
            if (active)
                Assert.Equal(delivery.Id, Assert.Single(deliveries).Id);
            else
            {
                Assert.Empty(deliveries);
                Assert.Empty(receiver.Events);
            }
        }
        finally
        {
            await restarted.StopAsync(CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Integration", "Integration")]
    public async Task DeletedWebhookOrInvoiceDoesNotBlockLaterEvents(bool deleteWebhook)
    {
        var db = CreateDBTester();
        await db.MigrateAsync();
        var (stores, id) = await CreateWebhook(db);
        var settings = (await stores.GetWebhook(id)).GetBlob();
        using var receiver = new Receiver { Healthy = true };
        var sender = new WebhookSender(stores, receiver, db.CreateContextFactory(), NullLogger<WebhookSender>.Instance);
        await sender.StartAsync(CancellationToken.None);
        try
        {
            var first = WebhookDeliveryData.Create(id);
            var created = new WebhookInvoiceEvent(WebhookEventType.InvoiceCreated, "store")
            {
                WebhookId = id,
                InvoiceId = "deleted-invoice",
                DeliveryId = first.Id,
                OriginalDeliveryId = first.Id,
                Timestamp = first.Timestamp
            };
            if (deleteWebhook)
                await stores.DeleteWebhook("store", id);
            Assert.Equal(!deleteWebhook, await sender.EnqueueDelivery(new(id, created, first, settings)));

            var nextId = deleteWebhook ? await stores.CreateWebhook("store", settings) : id;
            var next = WebhookDeliveryData.Create(nextId);
            var settled = new WebhookEvent
            {
                WebhookId = nextId,
                Type = "InvoiceSettled",
                DeliveryId = next.Id,
                OriginalDeliveryId = next.Id,
                Timestamp = next.Timestamp
            };
            Assert.True(await sender.EnqueueDelivery(new(nextId, settled, next, settings)));
            await receiver.Settled.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await TestUtils.EventuallyAsync(async () =>
            {
                await using var ctx = db.CreateContext();
                Assert.False(await ctx.PendingWebhookDeliveries.AnyAsync());
                Assert.False(await ctx.InvoiceWebhookDeliveries.AnyAsync());
                Assert.Equal(deleteWebhook ? 1 : 2, await ctx.WebhookDeliveries.CountAsync());
            });
            Assert.Equal(deleteWebhook ? new[] { "InvoiceSettled" } : new[] { "InvoiceCreated", "InvoiceSettled" },
                receiver.Events.ToArray());
        }
        finally
        {
            await sender.StopAsync(CancellationToken.None);
        }
    }

    private static async Task<(StoreRepository Stores, string Id)> CreateWebhook(DatabaseTester db)
    {
        var factory = db.CreateContextFactory();
        var stores = new StoreRepository(factory, new JsonSerializerSettings(), db.CreateEventAggregator(), null);
        await using (var ctx = db.CreateContext())
        {
            ctx.Stores.Add(new Data.StoreData { Id = "store", StoreName = "Test", DerivationStrategies = "{}", StoreBlob = "{}" });
            await ctx.SaveChangesAsync();
        }
        var id = await stores.CreateWebhook("store", new WebhookBlob
        {
            Url = "https://receiver.test/",
            AutomaticRedelivery = true,
            AuthorizedEvents = new AuthorizedWebhookEvents { Everything = true }
        });
        return (stores, id);
    }

    private sealed class Receiver : HttpMessageHandler, IHttpClientFactory
    {
        public bool Block { get; set; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Healthy { get; set; }
        public ConcurrentQueue<string> Events { get; } = new();
        public TaskCompletionSource Settled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public HttpClient CreateClient(string name) => new(this, false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Started.TrySetResult();
            if (Block)
                await Task.Delay(Timeout.Infinite, cancellationToken);
            var evt = JsonConvert.DeserializeObject<WebhookEvent>(await request.Content.ReadAsStringAsync(cancellationToken));
            Events.Enqueue(evt.Type);
            if (evt.Type == "InvoiceSettled")
                Settled.TrySetResult();
            return new HttpResponseMessage(Healthy ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable);
        }
    }
}
