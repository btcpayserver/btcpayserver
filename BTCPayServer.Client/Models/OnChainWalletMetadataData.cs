#nullable enable
using System.Collections.Generic;

namespace BTCPayServer.Client.Models
{
    public class OnChainWalletMetadataData
    {
        public string Label { get; set; } = "";
        public string? OutputDescriptor { get; set; }
        public string DerivationScheme { get; set; } = "";
        public List<AccountKeyData> AccountKeys { get; set; } = new();

        public class AccountKeyData
        {
            public string AccountKey { get; set; } = "";
            public string? MasterFingerprint { get; set; }
            public string? AccountKeyPath { get; set; }
        }
    }
}
