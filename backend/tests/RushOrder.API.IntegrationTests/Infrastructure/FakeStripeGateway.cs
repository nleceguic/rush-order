using System.Collections.Concurrent;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.API.IntegrationTests.Infrastructure;

/// <summary>In-memory Stripe gateway — returns deterministic test data without hitting Stripe's API.</summary>
public sealed class FakeStripeGateway : IStripeGateway
{
    /// <summary>Amount in cents of every intent opened, by intent id.</summary>
    public ConcurrentDictionary<string, long> Intents { get; } = new();

    public ConcurrentBag<string> Cancelled { get; } = [];

    public Task<StripeIntentResult> CreatePaymentIntentAsync(
        long amountCents,
        string currency,
        string? connectAccountId,
        Guid paymentId,
        Guid tableId,
        CancellationToken cancellationToken = default)
    {
        var intentId = $"pi_test_{paymentId:N}";
        Intents[intentId] = amountCents;
        return Task.FromResult(new StripeIntentResult(intentId, $"{intentId}_secret_test"));
    }

    public Task CancelPaymentIntentAsync(string paymentIntentId, CancellationToken cancellationToken = default)
    {
        Cancelled.Add(paymentIntentId);
        return Task.CompletedTask;
    }

    public Task<string> CreateRefundAsync(
        string paymentIntentId,
        long? amountCents,
        string reason,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
        => Task.FromResult($"re_test_{Guid.NewGuid():N}");
}
