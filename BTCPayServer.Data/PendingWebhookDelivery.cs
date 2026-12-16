using System;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace BTCPayServer.Data;

[Table("pending_webhook_deliveries")]
[Index(nameof(WebhookId), nameof(Id))]
public class PendingWebhookDelivery
{
    [Column("id")]
    public long Id { get; set; }

    [Column("webhook_id")]
    public string WebhookId { get; set; }
    public WebhookData Webhook { get; set; }

    [Column("request")]
    public byte[] Request { get; set; }

    [Column("attempt")]
    public int Attempt { get; set; }

    [Column("due_at")]
    public DateTimeOffset DueAt { get; set; }
}
