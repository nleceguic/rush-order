using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Payments;

public sealed record TicketItemDto(string Name, int Quantity, decimal LineTotal);

public sealed record TicketIssuerDto(
    string Number, string LegalName, string TaxId, string FiscalAddress, string TableName, string Method);

/// <summary>The simplified invoice of one payment.</summary>
/// <param name="PaidAt">On the restaurant's clock.</param>
/// <param name="Total">What was charged, tip and all.</param>
/// <param name="TaxableBase">The total without the tip and without the VAT inside it.</param>
public sealed record TicketDto(
    string RestaurantName, string RestaurantPhone, DateTimeOffset PaidAt, IReadOnlyList<TicketItemDto> Items,
    decimal TaxableBase, decimal TaxAmount, decimal TaxRate, decimal DiscountAmount, decimal TipAmount, decimal Total,
    string Currency, TicketIssuerDto Ticket);

public sealed class PaymentsApiClient : ApiClientBase
{
    public PaymentsApiClient(HttpClient http, ILogger<PaymentsApiClient> logger) : base(http, logger) { }

    public Task<Result<TicketDto>> GetTicketAsync(Guid paymentId, CancellationToken ct = default) =>
        GetAsync<TicketDto>($"api/v1/payments/{paymentId}/ticket", ct);

    public Task<Result<byte[]>> GetTicketPdfAsync(Guid paymentId, CancellationToken ct = default) =>
        GetBytesAsync($"api/v1/payments/{paymentId}/ticket.pdf", ct);
}
