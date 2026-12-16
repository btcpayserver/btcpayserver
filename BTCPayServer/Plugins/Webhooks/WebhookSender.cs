#nullable enable
using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Client.Models;
using BTCPayServer.Data;
using BTCPayServer.Services.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NBitcoin.DataEncoders;
using Newtonsoft.Json;
using Npgsql;
using WebhookDeliveryData = BTCPayServer.Data.WebhookDeliveryData;

namespace BTCPayServer.Plugins.Webhooks;

/// <summary>
///     This class sends webhook notifications
///     It also makes sure the events sent to a webhook are sent in order to the webhook
/// </summary>
public class WebhookSender(
    StoreRepository storeRepository,
    IHttpClientFactory httpClientFactory,
    ApplicationDbContextFactory dbContextFactory,
    ILogger<WebhookSender> logger)
    : IHostedService
{
    public const string OnionNamedClient = "greenfield-webhook.onion";
    public const string ClearnetNamedClient = "greenfield-webhook.clearnet";
    public static string[] AllClients = new[] { OnionNamedClient, ClearnetNamedClient };
    public static readonly JsonSerializerSettings DefaultSerializerSettings;


    private readonly MultiProcessingQueue _processingQueue = new();

    private readonly Encoding _utf8 = new UTF8Encoding(false);


    static WebhookSender()
    {
        DefaultSerializerSettings = WebhookEvent.DefaultSerializerSettings;
    }

    private StoreRepository StoreRepository { get; } = storeRepository;
    private IHttpClientFactory HttpClientFactory { get; } = httpClientFactory;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var db = dbContextFactory.CreateContext();
        var ids = await db.PendingWebhookDeliveries.Select(p => p.WebhookId).Distinct().ToListAsync(cancellationToken);
        foreach (var id in ids)
            Schedule(id);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        var stopping = _processingQueue.Abort(cancellationToken);
        await stopping;
    }


    private HttpClient GetClient(Uri uri)
    {
        return HttpClientFactory.CreateClient(uri.IsOnion() ? OnionNamedClient : ClearnetNamedClient);
    }

    public async Task<string?> Redeliver(string deliveryId)
    {
        var deliveryRequest = await CreateRedeliveryRequest(deliveryId);
        if (deliveryRequest is null)
            return null;
        return await EnqueueDelivery(deliveryRequest) ? deliveryRequest.Delivery.Id : null;
    }

    private async Task<WebhookDeliveryRequest?> CreateRedeliveryRequest(string deliveryId)
    {
        await using var ctx = dbContextFactory.CreateContext();
        var webhookDelivery = await ctx.WebhookDeliveries.AsNoTracking()
            .Where(o => o.Id == deliveryId)
            .Select(o => new { o.Webhook, Delivery = o })
            .FirstOrDefaultAsync();
        if (webhookDelivery is null)
            return null;
        var oldDeliveryBlob = webhookDelivery.Delivery.GetBlob();
        var newDelivery = WebhookDeliveryData.Create(webhookDelivery.Webhook.Id);
        WebhookDeliveryBlob newDeliveryBlob = new();
        newDeliveryBlob.Request = oldDeliveryBlob?.Request;
        if (newDeliveryBlob.IsPruned())
            return null;
        var webhookEvent = newDeliveryBlob.ReadRequestAs<WebhookEvent>();
        webhookEvent.DeliveryId = newDelivery.Id;
        webhookEvent.WebhookId = webhookDelivery.Webhook.Id;
        // if we redelivered a redelivery, we still want the initial delivery here
        webhookEvent.OriginalDeliveryId ??= deliveryId;
        webhookEvent.IsRedelivery = true;
        newDeliveryBlob.Request = ToBytes(webhookEvent);
        newDelivery.SetBlob(newDeliveryBlob);
        return new WebhookDeliveryRequest(webhookDelivery.Webhook.Id, webhookEvent, newDelivery,
            webhookDelivery.Webhook.GetBlob());
    }

    public async Task<bool> EnqueueDelivery(WebhookDeliveryRequest context)
    {
        await using var db = dbContextFactory.CreateContext();
        db.PendingWebhookDeliveries.Add(new PendingWebhookDelivery
        {
            WebhookId = context.WebhookId,
            Request = ToBytes(context.WebhookEvent),
            DueAt = context.Delivery.Timestamp
        });
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ForeignKeyViolation,
            ConstraintName: "FK_pending_webhook_deliveries_Webhooks_webhook_id"
        })
        {
            // The webhook disappeared after the provider selected its recipients.
            return false;
        }
        Schedule(context.WebhookId);
        return true;
    }

    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10),
        TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10)
    ];

    private void Schedule(string webhookId)
    {
        _processingQueue.Enqueue(webhookId, token => Process(webhookId, token));
    }

    private async Task Process(string webhookId, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await using var db = dbContextFactory.CreateContext();
                var pending = await db.PendingWebhookDeliveries
                    .Where(p => p.WebhookId == webhookId)
                    .OrderBy(p => p.Id)
                    .FirstOrDefaultAsync(cancellationToken);
                if (pending is null)
                    return;

                var delay = pending.DueAt - DateTimeOffset.UtcNow;
                if (delay > TimeSpan.Zero)
                    await Task.Delay(delay, cancellationToken);

                var evt = new WebhookDeliveryBlob { Request = pending.Request }.ReadRequestAs<WebhookEvent>();
                var webhook = (await StoreRepository.GetWebhook(webhookId))?.GetBlob();
                if (webhook is null || !webhook.ShouldDeliver(evt.Type) ||
                    (pending.Attempt > 0 && !webhook.AutomaticRedelivery))
                {
                    db.Remove(pending);
                    await db.SaveChangesAsync(cancellationToken);
                    continue;
                }

                var delivery = new WebhookDeliveryData
                {
                    Id = evt.DeliveryId,
                    WebhookId = webhookId,
                    Timestamp = pending.DueAt
                };
                var result = await SendDelivery(new(webhookId, evt, delivery, webhook), pending.Request, cancellationToken);
                if (result.ShouldRetry && webhook.AutomaticRedelivery && pending.Attempt < RetryDelays.Length)
                {
                    evt.IsRedelivery = true;
                    evt.DeliveryId = WebhookDeliveryData.Create(webhookId).Id;
                    pending.Request = ToBytes(evt);
                    pending.DueAt = DateTimeOffset.UtcNow + RetryDelays[pending.Attempt];
                    pending.Attempt++;
                }
                else
                {
                    db.Remove(pending);
                }
                // Record the attempt and advance the queue in the same transaction.
                await StoreRepository.SaveWebhookDelivery(db, delivery);
            }
        }
        catch when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error when processing a webhook");
        }
    }

    private async Task<DeliveryResult> SendDelivery(WebhookDeliveryRequest ctx, byte[] bytes, CancellationToken cancellationToken)
    {
        Uri uri = new(ctx.WebhookBlob.Url, UriKind.Absolute);
        var httpClient = GetClient(uri);
        using HttpRequestMessage request = new();
        request.RequestUri = uri;
        request.Method = HttpMethod.Post;
        ByteArrayContent content = new(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using HMACSHA256 hmac = new(_utf8.GetBytes(ctx.WebhookBlob.Secret ?? string.Empty));
        var sig = Encoders.Hex.EncodeData(hmac.ComputeHash(bytes));
        content.Headers.Add("BTCPay-Sig", $"sha256={sig}");
        request.Content = content;
        ctx.Delivery.DeliveryTime = DateTimeOffset.UtcNow;
        var deliveryBlob = ctx.Delivery.GetBlob() ?? new WebhookDeliveryBlob();
        deliveryBlob.Request = bytes;
        try
        {
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                deliveryBlob.Status = WebhookDeliveryStatus.HttpError;
                deliveryBlob.ErrorMessage = $"HTTP Error Code {(int)response.StatusCode}";
            }
            else
            {
                deliveryBlob.Status = WebhookDeliveryStatus.HttpSuccess;
            }

            deliveryBlob.HttpCode = (int)response.StatusCode;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            deliveryBlob.Status = WebhookDeliveryStatus.Failed;
            deliveryBlob.ErrorMessage = ex.Message;
        }

        ctx.Delivery.SetBlob(deliveryBlob);

        return new DeliveryResult
        {
            ShouldRetry = deliveryBlob.HttpCode switch
            {
                // Retry on server errors (5xx)
                >= 500 and <= 599 => true,
                // Retry on rate limiting
                429 => true,
                // Retry on request timeout
                408 => true,
                // Retry when no HTTP code (network/connection errors)
                null => true,
                // Don't retry on client errors (4xx except 408, 429) or success (2xx, 3xx)
                _ => false
            },
            DeliveryId = ctx.Delivery.Id,
            ErrorMessage = deliveryBlob.ErrorMessage
        };
    }

    private byte[] ToBytes(WebhookEvent webhookEvent)
    {
        var str = JsonConvert.SerializeObject(webhookEvent, Formatting.Indented, DefaultSerializerSettings);
        var bytes = _utf8.GetBytes(str);
        return bytes;
    }

    public async Task<WebhookData[]> GetWebhooks(string invoiceStoreId, string? webhookEventType)
    {
        return (await StoreRepository.GetWebhooks(invoiceStoreId)).Where(data => webhookEventType is null || data.GetBlob().ShouldDeliver(webhookEventType))
            .ToArray();
    }
    public class WebhookDeliveryRequest(
        string webhookId,
        WebhookEvent webhookEvent,
        WebhookDeliveryData delivery,
        WebhookBlob webhookBlob)
    {
        public WebhookEvent WebhookEvent { get; } = webhookEvent;
        public WebhookDeliveryData Delivery { get; } = delivery;
        public WebhookBlob WebhookBlob { get; } = webhookBlob;
        public string WebhookId { get; } = webhookId;
    }

    public class DeliveryResult
    {
        public string? DeliveryId { get; set; }
        public bool ShouldRetry { get; set; }
        public string? ErrorMessage { get; set; }
    }
}
