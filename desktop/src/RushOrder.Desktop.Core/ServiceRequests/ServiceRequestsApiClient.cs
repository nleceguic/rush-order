using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.ServiceRequests;

/// <summary>A table calling the waiter or asking for the bill.</summary>
/// <param name="Type">CallWaiter or RequestBill.</param>
/// <param name="Status">Pending, Acknowledged or Resolved.</param>
public sealed record ServiceRequestDto(
    Guid Id,
    Guid RestaurantId,
    Guid TableId,
    string TableName,
    string Type,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AcknowledgedAt,
    DateTimeOffset? ResolvedAt);

public sealed class ServiceRequestsApiClient : ApiClientBase
{
    public ServiceRequestsApiClient(HttpClient http, ILogger<ServiceRequestsApiClient> logger) : base(http, logger) { }

    /// <summary>Pending and acknowledged requests, oldest first.</summary>
    public Task<Result<IReadOnlyList<ServiceRequestDto>>> GetOpenAsync(Guid? restaurantId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ServiceRequestDto>>(Uri("api/v1/service-requests", ("restaurantId", restaurantId)), ct);

    public Task<Result<ServiceRequestDto>> AcknowledgeAsync(Guid requestId, CancellationToken ct = default) =>
        SendAsync<ServiceRequestDto>(HttpMethod.Post, $"api/v1/service-requests/{requestId}/acknowledge", null, ct);

    public Task<Result<ServiceRequestDto>> ResolveAsync(Guid requestId, CancellationToken ct = default) =>
        SendAsync<ServiceRequestDto>(HttpMethod.Post, $"api/v1/service-requests/{requestId}/resolve", null, ct);
}
