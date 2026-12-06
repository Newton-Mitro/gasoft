namespace Finora.Infrastructure.Payments;

public sealed class StripeOptions
{
    public const string SectionName = "Payments:Stripe";

    public string SecretKey { get; set; } = "";
    public string WebhookSecret { get; set; } = "";
    public string ApiBaseUrl { get; set; } = "";
    public string PosReturnUrl { get; set; } = "";
    public string CommerceReturnUrl { get; set; } = "";
}
