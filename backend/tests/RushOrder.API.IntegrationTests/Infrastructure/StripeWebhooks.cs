using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RushOrder.API.IntegrationTests.Infrastructure;

/// <summary>Builds signed Stripe webhook requests the way Stripe sends them.</summary>
public static class StripeWebhooks
{
    public static HttpRequestMessage Signed(
        string eventType, object dataObject, string? secret = null, string? apiVersion = null)
    {
        var body = Payload(eventType, dataObject, apiVersion);
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/webhook")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("Stripe-Signature", Signature(body, secret ?? TestConstants.StripeWebhookSecret));
        return request;
    }

    public static HttpRequestMessage IntentSucceeded(string intentId, long amountCents) =>
        Signed("payment_intent.succeeded", new
        {
            id = intentId,
            @object = "payment_intent",
            amount = amountCents,
            currency = "eur",
            status = "succeeded"
        });

    public static HttpRequestMessage IntentFailed(string intentId, long amountCents, string message) =>
        Signed("payment_intent.payment_failed", new
        {
            id = intentId,
            @object = "payment_intent",
            amount = amountCents,
            currency = "eur",
            status = "requires_payment_method",
            last_payment_error = new { message, type = "card_error", code = "card_declined" }
        });

    public static string Payload(string eventType, object dataObject, string? apiVersion = null) =>
        JsonSerializer.Serialize(new
        {
            id = $"evt_test_{Guid.NewGuid():N}",
            @object = "event",
            api_version = apiVersion ?? Stripe.StripeConfiguration.ApiVersion,
            created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            livemode = false,
            pending_webhooks = 0,
            // Stripe.net fails to parse events without "request" (real events always carry it).
            request = new { id = (string?)null, idempotency_key = (string?)null },
            type = eventType,
            data = new { @object = dataObject }
        });

    /// <summary>A Stripe-compatible signature header: "t={unix_timestamp},v1={hmac_sha256_hex}".</summary>
    public static string Signature(string payload, string secret)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{payload}"));
        return $"t={timestamp},v1={Convert.ToHexString(hash).ToLowerInvariant()}";
    }
}
