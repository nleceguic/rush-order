using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Menu.DTOs;

namespace RushOrder.Application.Promotions.Queries;

public record GetActivePromotionsQuery(Guid RestaurantId) : IQuery<IReadOnlyList<PromotionDto>>;

public sealed class GetActivePromotionsQueryHandler : IRequestHandler<GetActivePromotionsQuery, IReadOnlyList<PromotionDto>>
{
    private readonly ITenantResolver _tenantResolver;
    private readonly ICurrentTenantService _currentTenant;
    private readonly IPromotionRepository _promotionRepository;

    public GetActivePromotionsQueryHandler(
        ITenantResolver tenantResolver,
        ICurrentTenantService currentTenant,
        IPromotionRepository promotionRepository)
    {
        _tenantResolver = tenantResolver;
        _currentTenant = currentTenant;
        _promotionRepository = promotionRepository;
    }

    public async Task<IReadOnlyList<PromotionDto>> Handle(GetActivePromotionsQuery request, CancellationToken cancellationToken)
    {
        // Public endpoint (PWA landing page): bind the restaurant's tenant first.
        if (!_currentTenant.TryBind(await _tenantResolver.FindByRestaurantAsync(request.RestaurantId, cancellationToken)))
            return [];

        var promotions = await _promotionRepository.GetActiveByRestaurantAsync(request.RestaurantId, cancellationToken);

        return promotions
            .Select(p => new PromotionDto(p.Id, p.Name, p.Description ?? string.Empty))
            .ToList()
            .AsReadOnly();
    }
}
