using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Gasoft.Infrastructure.Payments;

public static class StripeWebhookSignatureVerifier
{
    private static readonly TimeSpan SignatureTolerance = TimeSpan.FromMinutes(5);

    public static bool IsValid(
        string payload,
        string signatureHeader,
        string webhookSecret,
        DateTimeOffset? now = null)
    {
        if (string.IsNullOrWhiteSpace(payload) ||
            string.IsNullOrWhiteSpace(signatureHeader) ||
            string.IsNullOrWhiteSpace(webhookSecret))
            return false;

        long? timestamp = null;
        var signatures = new List<string>();
        foreach (var part in signatureHeader.Split(','))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0) continue;

            var key = part[..separator].Trim();
            var value = part[(separator + 1)..].Trim();
            if (key == "t" &&
                long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedTimestamp))
                timestamp = parsedTimestamp;
            else if (key == "v1" && !string.IsNullOrWhiteSpace(value))
                signatures.Add(value);
        }

        if (!timestamp.HasValue || signatures.Count == 0) return false;
        if (timestamp.Value is < -62135596800 or > 253402300799) return false;
        var signedAt = DateTimeOffset.FromUnixTimeSeconds(timestamp.Value);
        if (Math.Abs(((now ?? DateTimeOffset.UtcNow) - signedAt).TotalSeconds) > SignatureTolerance.TotalSeconds)
            return false;

        var signedPayload = $"{timestamp.Value}.{payload}";
        var expected = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(webhookSecret),
            Encoding.UTF8.GetBytes(signedPayload));

        return signatures.Any(signature =>
        {
            try
            {
                var provided = Convert.FromHexString(signature);
                return CryptographicOperations.FixedTimeEquals(expected, provided);
            }
            catch (FormatException)
            {
                return false;
            }
        });
    }
}
