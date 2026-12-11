using MediatR;
using RushOrder.Application.Analytics.Home;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Application.Kitchen;

public record GetKitchenSettingsQuery(Guid RestaurantId) : IQuery<KitchenSettingsDto>;

public sealed class GetKitchenSettingsQueryHandler : IRequestHandler<GetKitchenSettingsQuery, KitchenSettingsDto>
{
    private readonly IRestaurantRepository _restaurants;
    private readonly IKitchenStationRepository _stations;

    public GetKitchenSettingsQueryHandler(IRestaurantRepository restaurants, IKitchenStationRepository stations)
    {
        _restaurants = restaurants;
        _stations = stations;
    }

    public async Task<KitchenSettingsDto> Handle(GetKitchenSettingsQuery request, CancellationToken cancellationToken)
    {
        var restaurant = await _restaurants.GetRequiredAsync(request.RestaurantId, cancellationToken);
        return KitchenSettingsDto.From(restaurant, await _stations.GetByRestaurantAsync(request.RestaurantId, cancellationToken));
    }
}
