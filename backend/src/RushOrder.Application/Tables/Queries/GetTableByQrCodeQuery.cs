using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Tables.DTOs;

namespace RushOrder.Application.Tables.Queries;

public record GetTableByQrCodeQuery(string QrCode) : IQuery<TablePublicDto?>;

public sealed class GetTableByQrCodeQueryHandler : IRequestHandler<GetTableByQrCodeQuery, TablePublicDto?>
{
    private readonly ITenantResolver _tenantResolver;
    private readonly ICurrentTenantService _currentTenant;
    private readonly ITableRepository _tableRepository;
    private readonly IRestaurantRepository _restaurantRepository;
    private readonly IJwtTokenService _jwtTokenService;

    public GetTableByQrCodeQueryHandler(
        ITenantResolver tenantResolver,
        ICurrentTenantService currentTenant,
        ITableRepository tableRepository,
        IRestaurantRepository restaurantRepository,
        IJwtTokenService jwtTokenService)
    {
        _tenantResolver = tenantResolver;
        _currentTenant = currentTenant;
        _tableRepository = tableRepository;
        _restaurantRepository = restaurantRepository;
        _jwtTokenService = jwtTokenService;
    }

    public async Task<TablePublicDto?> Handle(GetTableByQrCodeQuery request, CancellationToken cancellationToken)
    {
        if (!_currentTenant.TryBind(await _tenantResolver.FindByQrCodeAsync(request.QrCode, cancellationToken)))
            return null;

        var table = await _tableRepository.GetByQrCodeAsync(request.QrCode, cancellationToken);
        if (table is null) return null;

        var restaurant = await _restaurantRepository.GetByIdAsync(table.RestaurantId, cancellationToken);
        if (restaurant is null || !restaurant.IsActive) return null;

        var session = _jwtTokenService.GenerateQrSessionToken(table.Id, table.RestaurantId, table.TenantId);

        return new TablePublicDto(
            table.Id,
            table.Name,
            table.Capacity,
            table.Zone,
            restaurant.Id,
            restaurant.Name,
            restaurant.Currency,
            restaurant.LogoUrl,
            restaurant.CoverUrl,
            restaurant.Settings.UpsellingEnabled,
            AvailableLocales: ["es"],
            restaurant.TaxRate,
            OnlinePaymentEnabled: restaurant.StripeAccountId is not null,
            WelcomeMessage: null,
            SessionToken: session.Token,
            SessionExpiresAt: session.ExpiresAt);
    }
}
