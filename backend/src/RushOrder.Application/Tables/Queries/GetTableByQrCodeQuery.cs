using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Tables.DTOs;

namespace RushOrder.Application.Tables.Queries;

/// <summary>
/// Resolves a scanned QR code and opens a table session: the response carries the signed token
/// the guest sends on every order, round, status and payment request for that table.
/// </summary>
public record GetTableByQrCodeQuery(string QrCode) : IQuery<TablePublicDto?>;

public sealed class GetTableByQrCodeQueryHandler : IRequestHandler<GetTableByQrCodeQuery, TablePublicDto?>
{
    private readonly ITableQrResolver _qrResolver;
    private readonly ICurrentTenantService _tenant;
    private readonly ITableRepository _tableRepository;
    private readonly IRestaurantRepository _restaurantRepository;
    private readonly IJwtTokenService _tokenService;

    public GetTableByQrCodeQueryHandler(
        ITableQrResolver qrResolver,
        ICurrentTenantService tenant,
        ITableRepository tableRepository,
        IRestaurantRepository restaurantRepository,
        IJwtTokenService tokenService)
    {
        _qrResolver = qrResolver;
        _tenant = tenant;
        _tableRepository = tableRepository;
        _restaurantRepository = restaurantRepository;
        _tokenService = tokenService;
    }

    public async Task<TablePublicDto?> Handle(GetTableByQrCodeQuery request, CancellationToken cancellationToken)
    {
        var reference = await _qrResolver.ResolveAsync(request.QrCode, cancellationToken);
        if (reference is null) return null;

        // A staff member scanning another tenant's QR keeps their own tenant: treat it as unknown.
        if (_tenant.TenantId is { } current && current != reference.TenantId) return null;
        _tenant.BindTenant(reference.TenantId);

        var table = await _tableRepository.GetByIdAsync(reference.TableId, cancellationToken);
        if (table is null) return null;

        var restaurant = await _restaurantRepository.GetByIdAsync(table.RestaurantId, cancellationToken);
        if (restaurant is null || !restaurant.IsActive) return null;

        var session = _tokenService.GenerateQrSessionToken(table);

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
            restaurant.Description,
            restaurant.Timezone,
            restaurant.Settings.EffectiveKitchenOpeningTime,
            restaurant.Settings.EffectiveKitchenClosingTime,
            session.Token,
            session.ExpiresAt);
    }
}
