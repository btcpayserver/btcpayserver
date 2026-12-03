#nullable enable
using BTCPayServer.Services.Invoices;
using Microsoft.AspNetCore.Mvc;

namespace BTCPayServer.Payments.Bitcoin
{
    public class BitcoinPaymentLinkExtension : IPaymentLinkExtension
    {

        public BitcoinPaymentLinkExtension(PaymentMethodId paymentMethodId, BTCPayNetwork network)
        {
            PaymentMethodId = paymentMethodId;
            Network = network;
        }
        public PaymentMethodId PaymentMethodId { get; }

        public BTCPayNetwork Network { get; }

        public string? GetPaymentLink(PaymentPrompt prompt, IUrlHelper? urlHelper)
        {
            var due = prompt.Calculate().Due;
            var bip21 = Network.GenerateBIP21(prompt.Destination, due);
            return bip21.ToString();
        }
    }
}
