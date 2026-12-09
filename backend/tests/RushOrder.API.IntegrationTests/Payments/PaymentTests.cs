using System.Net;
using System.Text;
using RushOrder.API.IntegrationTests.Infrastructure;

namespace RushOrder.API.IntegrationTests.Payments;

public sealed class PaymentTests : IntegrationTestBase
{
    public PaymentTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task Webhook_WithValidSignature_Returns200()
    {
        // No payment has this intent: the handler logs it and still acknowledges the event.
        var response = await Factory.CreateClient().SendAsync(
            StripeWebhooks.IntentSucceeded("pi_test_valid_sig_123", 2000));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Webhook_FromAnAccountOnANewerApiVersion_IsStillAccepted()
    {
        // Stripe sends events in the account's default API version (stripe listen does too),
        // which for a new account is newer than the one Stripe.net is pinned to.
        var response = await Factory.CreateClient().SendAsync(StripeWebhooks.Signed(
            "payment_intent.succeeded",
            new { id = "pi_test_newer_api", @object = "payment_intent", amount = 2000, currency = "eur", status = "succeeded" },
            apiVersion: "2026-11-18.endive"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Webhook_ForAnInvoiceOnANewerApiVersion_IsRefusedSoStripeRetries()
    {
        // Newer versions moved the subscription off the invoice: acknowledging it would lose the renewal.
        var response = await Factory.CreateClient().SendAsync(StripeWebhooks.Signed(
            "invoice.payment_succeeded",
            new { id = "in_test_newer_api", @object = "invoice", customer = "cus_test", currency = "eur" },
            apiVersion: "2026-11-18.endive"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Webhook_WithInvalidSignature_Returns400()
    {
        var response = await Factory.CreateClient().SendAsync(StripeWebhooks.Signed(
            "payment_intent.succeeded", new { id = "pi_test_bad_sig" }, secret: "whsec_not_ours"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Webhook_WithMissingSignatureHeader_Returns400()
    {
        var rawBody = StripeWebhooks.Payload("payment_intent.succeeded", new { id = "pi_test_no_header" });

        var response = await Factory.CreateClient().PostAsync(
            "/api/v1/payments/webhook",
            new StringContent(rawBody, Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Config_IsPublic_AndReturnsThePublishableKey()
    {
        var response = await Factory.CreateClient().GetAsync("/api/v1/payments/config");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("publishableKey");
    }
}
