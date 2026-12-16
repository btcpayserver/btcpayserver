namespace BTCPayServer;

public static class LengthLimits
{
    public const int MaxOrderIdLength = 512;
    public const int MaxCheckoutJsonLength = 256 * 1024;
    public const int MaxUrlLength = 2048;
    public const int MaxEmailLength = 254;
    public const int MaxExpirationDays = 36500;
}
