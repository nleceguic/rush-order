using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Reservations;

public sealed record ReservationSummaryDto(
    Guid Id,
    Guid? TableId,
    string GuestName,
    int PartySize,
    DateTimeOffset ReservedAt,
    string Status,
    string? Notes);

public sealed class ReservationsApiClient : ApiClientBase
{
    public ReservationsApiClient(HttpClient http, ILogger<ReservationsApiClient> logger) : base(http, logger) { }

    public Task<Result<IReadOnlyList<ReservationSummaryDto>>> GetReservationsAsync(
        Guid? restaurantId, DateTimeOffset date, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ReservationSummaryDto>>(
            Uri("api/v1/reservations", ("restaurantId", restaurantId), ("date", date)), ct);
}
