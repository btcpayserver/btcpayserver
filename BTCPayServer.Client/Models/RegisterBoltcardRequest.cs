using System;
using System.Collections.Generic;
using NBitcoin.JsonConverters;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;

namespace BTCPayServer.Client.Models
{
    public enum OnExistingBehavior
    {
        [Obsolete("Use Reset instead. Reset requires the card's LNURLW and authorizes reprogramming.")]
        KeepVersion,
        UpdateVersion,
        Reset
    }
    public class RegisterBoltcardRequest
    {
        [JsonProperty("LNURLW")]
        public string LNURLW { get; set; }
        [JsonConverter(typeof(HexJsonConverter))]
        [JsonProperty("UID")]
        public byte[] UID { get; set; }
        [JsonConverter(typeof(StringEnumConverter))]
        public OnExistingBehavior? OnExisting { get; set; }
        [JsonExtensionData(ReadData = false)]
        public IDictionary<string, JToken> AdditionalData { get; set; } = new Dictionary<string, JToken>();
    }
    public class RegisterBoltcardResponse
    {
        [JsonProperty("LNURLW")]
        public string LNURLW { get; set; }
        public int Version { get; set; }
        [JsonProperty("K0")]
        public string K0 { get; set; }
        [JsonProperty("K1")]
        public string K1 { get; set; }
        [JsonProperty("K2")]
        public string K2 { get; set; }
        [JsonProperty("K3")]
        public string K3 { get; set; }
        [JsonProperty("K4")]
        public string K4 { get; set; }
    }
}
