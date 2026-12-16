using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Rating;
using Newtonsoft.Json.Linq;

namespace BTCPayServer.Services.Rates
{
    public class CoinDCXRateProvider : IRateProvider
    {
        private readonly HttpClient _httpClient;
        
        public RateSourceInfo RateSourceInfo => new("coindcx", "CoinDCX", "https://api.coindcx.com/exchange/ticker");

        public CoinDCXRateProvider(HttpClient httpClient)
        {
            _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        }

        public async Task<PairRate[]> GetRatesAsync(CancellationToken cancellationToken)
        {
            using var response = await _httpClient.GetAsync(RateSourceInfo.Url, cancellationToken);
            response.EnsureSuccessStatusCode();
            
            var jarray = await response.Content.ReadAsAsync<JArray>(cancellationToken);
            
            var rates = new System.Collections.Generic.List<PairRate>();

            foreach (var item in jarray)
            {
                var market = item["market"]?.Value<string>();
                if (string.IsNullOrEmpty(market))
                    continue;

                if (TryParseMarket(market, out var pair))
                {
                    var bid = item["bid"]?.Value<decimal>();
                    var ask = item["ask"]?.Value<decimal>();

                    if (bid.HasValue && ask.HasValue && bid.Value > 0 && ask.Value > 0)
                    {
                        rates.Add(new PairRate(pair, new BidAsk(bid.Value, ask.Value)));
                    }
                }
            }

            return rates.ToArray();
        }

        // CoinDCX names markets by gluing the base and quote codes together (USDTINR, ETHUSDT, MATICINR).
        // Split on the quote currency: the generic parser would read USDTINR as USD_TINR.
        static readonly string[] QuoteCurrencies = { "USDT", "USDC", "INR", "BTC", "ETH", "BNB" };

        static bool TryParseMarket(string market, out CurrencyPair pair)
        {
            foreach (var quote in QuoteCurrencies)
            {
                if (market.Length > quote.Length && market.EndsWith(quote, StringComparison.OrdinalIgnoreCase))
                {
                    pair = new CurrencyPair(market.Substring(0, market.Length - quote.Length), quote);
                    return true;
                }
            }
            return CurrencyPair.TryParse(market, out pair);
        }
    }
}
