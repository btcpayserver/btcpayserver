using NBitcoin;

namespace BTCPayServer.Plugins.Wallets.Views.ViewModels
{
    public class SigningContextModel
    {
        public SigningContextModel()
        {

        }
        public SigningContextModel(PSBT psbt)
        {
            PSBT = psbt.ToBase64();
        }
        public string PSBT { get; set; }
        public bool? EnforceLowR { get; set; }
        public string ChangeAddress { get; set; }

        public string PendingTransactionId { get; set; }
        public long BalanceChangeFromReplacement { get; set; }
        public string Comment { get; set; }
    }
}
