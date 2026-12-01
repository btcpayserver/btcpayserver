using BTCPayServer.Client.JsonConverters;
using NBitcoin;
using Newtonsoft.Json;

namespace BTCPayServer.Payments.PayJoin
{
    public class PayjoinProposal
    {
        [JsonConverter(typeof(SaneOutpointJsonConverter))]
        public OutPoint Outpoint { get; set; }
        public decimal Amount { get; set; }
    }
}
