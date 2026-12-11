using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Restaurants;

/// <summary>Who issues the restaurant's tickets; null until the owner fills it in.</summary>
public sealed record FiscalDataDto(string? LegalName, string? TaxId, string? FiscalAddress);

public sealed class RestaurantApiClient : ApiClientBase
{
    public RestaurantApiClient(HttpClient http, ILogger<RestaurantApiClient> logger) : base(http, logger) { }

    public Task<Result<FiscalDataDto>> GetFiscalDataAsync(Guid restaurantId, CancellationToken ct = default) =>
        GetAsync<FiscalDataDto>($"api/v1/restaurants/{restaurantId}/fiscal", ct);

    public Task<Result<FiscalDataDto>> SaveFiscalDataAsync(
        Guid restaurantId, string legalName, string taxId, string fiscalAddress, CancellationToken ct = default) =>
        SendAsync<FiscalDataDto>(
            HttpMethod.Put, $"api/v1/restaurants/{restaurantId}/fiscal", new { legalName, taxId, fiscalAddress }, ct);
}
