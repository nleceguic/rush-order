using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using RushOrder.API.Common;
using RushOrder.API.Options;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Common.Security;
using RushOrder.Application.Payments.Commands;
using RushOrder.Application.Payments.DTOs;
using RushOrder.Application.Payments.Queries;

namespace RushOrder.API.Controllers;

[Route("api/v1/payments")]
public sealed class PaymentsController : ApiController
{
    private readonly IStripeWebhookService _webhookService;
    private readonly string _publishableKey;

    public PaymentsController(
        IStripeWebhookService webhookService,
        IOptions<StripeApiOptions> stripeApiOptions)
    {
        _webhookService = webhookService;
        _publishableKey = stripeApiOptions.Value.PublishableKey;
    }

    // GET /api/v1/payments/config
    [HttpGet("config")]
    [AllowAnonymous]
    [EndpointSummary("Stripe publishable key")]
    [EndpointDescription("The key the web app loads Stripe.js with, so it never has to be baked into a build.")]
    [ProducesResponseType(typeof(ApiResponse<PaymentsConfigDto>), StatusCodes.Status200OK)]
    public IActionResult GetConfig() => OkData(new PaymentsConfigDto(_publishableKey));

    // GET /api/v1/payments/bill/{paymentId}
    [HttpGet("bill/{paymentId:guid}")]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [EndpointSummary("Status of a guest's bill payment")]
    [EndpointDescription(
        "Pending until the Stripe webhook reports the charge, then Completed or Failed. The phone " +
        "shows the payment as done only once this says Completed.")]
    [ProducesResponseType(typeof(ApiResponse<BillPaymentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetBillPayment(Guid paymentId, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new GetBillPaymentQuery(paymentId), ct)));

    // POST /api/v1/payments/bill/{paymentId}/cancel
    [HttpPost("bill/{paymentId:guid}/cancel")]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [EndpointSummary("Give up a bill payment before it is charged")]
    [EndpointDescription("Cancels the Stripe intent and frees the guest's part for the table. A payment no longer pending is left as it is.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> CancelBillPayment(Guid paymentId, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new CancelBillPaymentCommand(paymentId), ct);
            return NoContent();
        });

    // POST /api/v1/payments/bill/{paymentId}/receipt
    [HttpPost("bill/{paymentId:guid}/receipt")]
    [Authorize(Policy = AuthPolicies.TableSessionOrStaff)]
    [EndpointSummary("Email the receipt of a completed bill payment")]
    [EndpointDescription("Once per payment, to the address the guest types after paying.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> EmailReceipt(Guid paymentId, [FromBody] EmailReceiptRequest req, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            await Mediator.Send(new EmailPaymentReceiptCommand(paymentId, req.Email), ct);
            return NoContent();
        });

    // GET /api/v1/payments/{paymentId}/ticket
    [HttpGet("{paymentId:guid}/ticket")]
    [Authorize(Roles = "Admin,Owner,Manager,Waiter")]
    [EndpointSummary("The ticket of a payment, to print it")]
    [ProducesResponseType(typeof(ApiResponse<ReceiptData>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> GetTicket(Guid paymentId, CancellationToken ct) =>
        ExecuteAsync(async () => OkData(await Mediator.Send(new GetPaymentTicketQuery(paymentId), ct)));

    // GET /api/v1/payments/{paymentId}/ticket.pdf
    [HttpGet("{paymentId:guid}/ticket.pdf")]
    [Authorize(Roles = "Admin,Owner,Manager,Waiter")]
    [EndpointSummary("The ticket of a payment as a PDF")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> GetTicketPdf(Guid paymentId, [FromServices] IPdfReceiptService pdf, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var ticket = await Mediator.Send(new GetPaymentTicketQuery(paymentId), ct);
            return File(pdf.GenerateReceipt(ticket), "application/pdf", $"{ticket.Ticket!.Number}.pdf");
        });

    // GET /api/v1/payments/{orderId}
    [HttpGet("{orderId:guid}")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse<PaymentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetByOrder(Guid orderId, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var payment = await Mediator.Send(
                new Application.Payments.Queries.GetPaymentByOrderIdQuery(orderId), ct);

            return payment is null
                ? NotFoundResponse($"No payment found for order {orderId}.")
                : OkData(payment);
        });

    // POST /api/v1/payments/{id}/refund
    [HttpPost("{id:guid}/refund")]
    [Authorize(Roles = "Owner,Manager")]
    [ProducesResponseType(typeof(ApiResponse<PaymentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Refund(Guid id, [FromBody] RefundRequest req, CancellationToken ct) =>
        ExecuteAsync(async () =>
        {
            var result = await Mediator.Send(
                new RefundPaymentCommand(id, req.Amount, req.Reason ?? "requested_by_customer"), ct);
            return OkData(result);
        });

    // POST /api/v1/payments/webhook
    // Reads raw body — must be registered before body-reading middleware touches it
    [HttpPost("webhook")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Webhook(CancellationToken ct)
    {
        Request.EnableBuffering();
        using var reader = new StreamReader(Request.Body, leaveOpen: true);
        var rawBody = await reader.ReadToEndAsync(ct);

        var signature = Request.Headers["Stripe-Signature"].FirstOrDefault();
        if (string.IsNullOrEmpty(signature))
            return BadRequest("Missing Stripe-Signature header.");

        try
        {
            await _webhookService.ProcessAsync(rawBody, signature, ct);
            return Ok();
        }
        catch (InvalidOperationException)
        {
            return BadRequest("Webhook signature validation failed.");
        }
    }
}

// ── Request DTOs (controller-local, no need to pollute Application layer) ──

public record RefundRequest(decimal? Amount = null, string? Reason = null);
public record EmailReceiptRequest(string Email);
public record PaymentsConfigDto(string PublishableKey);
