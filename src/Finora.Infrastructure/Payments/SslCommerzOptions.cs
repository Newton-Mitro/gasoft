namespace Finora.Infrastructure.Payments;

public sealed class SslCommerzOptions
{
    public const string SectionName = "Payments:SSLCOMMERZ";

    public string StoreId { get; set; } = "";
    public string StorePassword { get; set; } = "";
    public bool Sandbox { get; set; } = true;
    public string CallbackBaseUrl { get; set; } = "";
    public string PosReturnUrl { get; set; } = "";
    public string CommerceReturnUrl { get; set; } = "";
    public string LicenseReturnUrl { get; set; } = "";
}
