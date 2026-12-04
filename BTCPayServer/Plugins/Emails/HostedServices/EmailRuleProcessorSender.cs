#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mail;
using System.Text.Encodings.Web;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Data;
using BTCPayServer.HostedServices;
using BTCPayServer.Plugins.Emails.Services;
using Microsoft.Extensions.Logging;
using MimeKit;
using Newtonsoft.Json.Linq;

namespace BTCPayServer.Plugins.Emails.HostedServices;

public interface ITriggerOwner
{
    Task BeforeSending(EmailRuleMatchContext context);
}

public record TriggerEvent(string? StoreId, string Trigger, JObject Model, ITriggerOwner? Owner)
{
    /// <summary>
    /// The JSON path of properties in a model that shouldn't be HTML encoded.
    /// </summary>
    public HashSet<string> RawHtml { get; } = new(StringComparer.OrdinalIgnoreCase);

    public override string ToString()
        => $"Trigger event '{Trigger}'";
}

public class EmailRuleMatchContext(
    TriggerEvent triggerEvent,
    EmailRuleData matchedRule)
{
    public TriggerEvent TriggerEvent { get; } = triggerEvent;
    public EmailRuleData MatchedRule { get; } = matchedRule;

    public List<MailboxAddress> To { get; set; } = new();
    public List<MailboxAddress> CC { get; set; } = new();
    public List<MailboxAddress> BCC { get; set; } = new();
}

public class StoreEmailRuleProcessorSender(
    ApplicationDbContextFactory dbContextFactory,
    EventAggregator eventAggregator,
    ILogger<StoreEmailRuleProcessorSender> logger,
    IEnumerable<IEmailTriggerEventTransformer> emailTriggerBodyTransformers,
    EmailSenderFactory emailSenderFactory)
    : EventHostedServiceBase(eventAggregator, logger)
{
    internal const int MaxRecipients = 100;
    internal const int MaxRecipientsLength = MaxRecipients * 160;

    protected override void SubscribeToEvents()
    {
        Subscribe<TriggerEvent>();
    }

    protected override async Task ProcessEvent(object evt, CancellationToken cancellationToken)
    {
        if (evt is TriggerEvent triggEvent)
        {
            await using var ctx = dbContextFactory.CreateContext();
            await Transform(ctx, triggEvent);
            var actionableRules = await ctx.EmailRules.GetMatches(triggEvent.StoreId, triggEvent.Trigger, triggEvent.Model);

            if (actionableRules.Length > 0)
            {
                var sender = await emailSenderFactory.GetEmailSender(triggEvent.StoreId);
                var model = new TextTemplate.TemplateModel(triggEvent.Model);
                foreach (var actionableRule in actionableRules)
                {
                    var matchedContext = new EmailRuleMatchContext(triggEvent, actionableRule);

                    var body = new TextTemplate(actionableRule.Body ?? "");
                    body.Encode = (v) =>
                    {
                        if (triggEvent.RawHtml.Contains(v.Path))
                            return v.Value;
                        return HtmlEncoder.Default.Encode(v.Value);
                    };
                    var subject = new TextTemplate(actionableRule.Subject ?? "");
                    AddToMatchedContext(model, matchedContext.To, actionableRule.To);
                    AddToMatchedContext(model, matchedContext.CC, actionableRule.CC);
                    AddToMatchedContext(model, matchedContext.BCC, actionableRule.BCC);

                    if (triggEvent.Owner is not null)
                        await triggEvent.Owner.BeforeSending(matchedContext);
                    if (matchedContext.To.Count == 0)
                        continue;
                    if (!IsWithinRecipientLimit(matchedContext.To, matchedContext.CC, matchedContext.BCC))
                    {
                        // This only happens when a plural placeholder expands to a pathological number of recipients.
                        continue;
                    }
                    sender.SendEmail(matchedContext.To.ToArray(), matchedContext.CC.ToArray(), matchedContext.BCC.ToArray(), subject.Render(model), body.Render(model));
                }
            }
        }
    }

    private async Task Transform(ApplicationDbContext ctx, TriggerEvent triggEvent)
    {
        var store = triggEvent.StoreId is null ? null : await ctx.Stores.FindAsync(triggEvent.StoreId);
        var context = new IEmailTriggerEventTransformer.Context(triggEvent, store);
        foreach (var transformer in emailTriggerBodyTransformers)
            transformer.Transform(context);
    }

    private void AddToMatchedContext(TextTemplate.TemplateModel model, List<MailboxAddress> mailboxAddresses, string[] rulesAddresses)
    {
        mailboxAddresses.AddRange(ParseEmailAddresses(model, rulesAddresses));
    }

    internal static MailboxAddress[] ParseEmailAddresses(JObject model, string recipient)
        => ParseEmailAddresses(model, [recipient]);

    internal static MailboxAddress[] ParseEmailAddresses(JObject model, string[] recipients)
        => ParseEmailAddresses(new TextTemplate.TemplateModel(model), recipients);

    internal static MailboxAddress[] ParseEmailAddresses(TextTemplate.TemplateModel model, string[] recipients)
    {
        // Apply the same total-field limit as the editor, before parsing any addresses.
        if (recipients.Sum(r => (long)r.Length) + Math.Max(0, recipients.Length - 1) > MaxRecipientsLength)
            return Array.Empty<MailboxAddress>();

        var rendered = new List<(string Emails, bool ExpectsSingleRecipient)>();
        var renderedLength = 0;
        foreach (var recipient in recipients)
        {
            var expectsSingleRecipient = false;
            var template = new TextTemplate(recipient)
            {
                // Bound Unicode normalization work in MailAddressCollection before parsing.
                MaxTemplateLength = MaxRecipientsLength,
                MaxOutputLength = MaxRecipientsLength,
                Encode = value =>
                {
                    expectsSingleRecipient |= !IsPluralPlaceholder(value.Path);
                    return value.Value;
                }
            };
            if (!template.TryRender(model, out var emails))
                return Array.Empty<MailboxAddress>();
            if (string.IsNullOrWhiteSpace(emails))
                continue;
            renderedLength += emails.Length + (rendered.Count == 0 ? 0 : 1);
            if (renderedLength > MaxRecipientsLength)
                return Array.Empty<MailboxAddress>();
            rendered.Add((emails, expectsSingleRecipient));
        }

        return rendered.SelectMany(r => ParseEmailAddresses(r.Emails, r.ExpectsSingleRecipient)).ToArray();
    }

    private static MailboxAddress[] ParseEmailAddresses(string emails, bool expectsSingleRecipient)
    {
        MailAddressCollection mailCollection = new();
        try
        {
            mailCollection.Add(emails);
        }
        catch (FormatException)
        {
            return Array.Empty<MailboxAddress>();
        }
        if (expectsSingleRecipient && mailCollection.Count != 1)
            return Array.Empty<MailboxAddress>();

        return mailCollection
            .Select(a =>
            {
                MailboxAddressValidator.TryParse(a.ToString(), out var oo);
                return oo;
            })
            .OfType<MailboxAddress>()
            .ToArray();
    }

    internal static bool IsWithinRecipientLimit(
        IReadOnlyCollection<MailboxAddress> to,
        IReadOnlyCollection<MailboxAddress> cc,
        IReadOnlyCollection<MailboxAddress> bcc)
    {
        return to.Count + cc.Count + bcc.Count <= MaxRecipients;
    }

    private static bool IsPluralPlaceholder(string path)
    {
        // In bracket notation (Metadata['emails']), the name ends before the closing "']".
        var name = path.EndsWith("']", StringComparison.Ordinal) ? path[..^2] : path[(path.LastIndexOf('.') + 1)..];
        // A trailing "s" denotes a multi-address placeholder, except for singular names such as "Address".
        return name.EndsWith("s", StringComparison.OrdinalIgnoreCase) &&
               !name.EndsWith("ss", StringComparison.OrdinalIgnoreCase);
    }
}
