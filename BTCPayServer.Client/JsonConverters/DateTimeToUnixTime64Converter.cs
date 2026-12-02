using System;
using NBitcoin.JsonConverters;
using Newtonsoft.Json;

namespace BTCPayServer.Client.JsonConverters
{
    public class DateTimeToUnixTime64Converter : DateTimeToUnixTimeConverter
    {
        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            // NBitcoin's writer limits timestamps to UInt32, although its reader accepts larger values.
            var time = value is DateTimeOffset offset ? offset : new DateTimeOffset(((DateTime)value).ToUniversalTime());
            writer.WriteValue(time.ToUnixTimeSeconds());
        }
    }
}
