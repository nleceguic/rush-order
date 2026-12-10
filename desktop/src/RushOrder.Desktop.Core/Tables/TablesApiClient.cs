using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Tables;

public sealed record TableDto(
    Guid Id,
    Guid RestaurantId,
    string Name,
    int Capacity,
    string? Zone,
    string QrCode,
    string QrUrl,
    string Status,
    double? PositionX,
    double? PositionY,
    DateTimeOffset CreatedAt);

public sealed class TablesApiClient : ApiClientBase
{
    public TablesApiClient(HttpClient http, ILogger<TablesApiClient> logger) : base(http, logger) { }

    public Task<Result<IReadOnlyList<TableDto>>> GetTablesAsync(Guid? restaurantId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<TableDto>>(Uri("api/v1/tables", ("restaurantId", restaurantId)), ct);
}
