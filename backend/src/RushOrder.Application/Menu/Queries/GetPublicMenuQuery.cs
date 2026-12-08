using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Menu.DTOs;
using RushOrder.Application.Products.DTOs;

namespace RushOrder.Application.Menu.Queries;

public record GetPublicMenuQuery(string QrToken) : IQuery<PublicMenuDto?>;

public sealed class GetPublicMenuQueryHandler : IRequestHandler<GetPublicMenuQuery, PublicMenuDto?>
{
    private readonly ITableQrResolver _qrResolver;
    private readonly ICurrentTenantService _tenant;
    private readonly ITableRepository _tableRepository;
    private readonly IRestaurantRepository _restaurantRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IProductRepository _productRepository;
    private readonly IPromotionRepository _promotionRepository;
    private readonly IMenuCacheService _cacheService;

    public GetPublicMenuQueryHandler(
        ITableQrResolver qrResolver,
        ICurrentTenantService tenant,
        ITableRepository tableRepository,
        IRestaurantRepository restaurantRepository,
        ICategoryRepository categoryRepository,
        IProductRepository productRepository,
        IPromotionRepository promotionRepository,
        IMenuCacheService cacheService)
    {
        _qrResolver = qrResolver;
        _tenant = tenant;
        _tableRepository = tableRepository;
        _restaurantRepository = restaurantRepository;
        _categoryRepository = categoryRepository;
        _productRepository = productRepository;
        _promotionRepository = promotionRepository;
        _cacheService = cacheService;
    }

    public async Task<PublicMenuDto?> Handle(GetPublicMenuQuery request, CancellationToken cancellationToken)
    {
        var cached = await _cacheService.GetMenuAsync(request.QrToken, cancellationToken);
        if (cached is not null) return cached;

        var reference = await _qrResolver.ResolveAsync(request.QrToken, cancellationToken);
        if (reference is null) return null;

        if (_tenant.TenantId is { } current && current != reference.TenantId) return null;
        _tenant.BindTenant(reference.TenantId);

        var table = await _tableRepository.GetByIdAsync(reference.TableId, cancellationToken);
        if (table is null) return null;

        var restaurant = await _restaurantRepository.GetByIdPublicAsync(table.RestaurantId, cancellationToken);
        if (restaurant is null || !restaurant.IsActive) return null;

        var categories = await _categoryRepository.GetByRestaurantPublicAsync(restaurant.Id, cancellationToken);
        // Sold-out dishes stay on the menu, flagged, so guests see them come back during service.
        // Ordering one is still refused when the order is created.
        var allProducts = await _productRepository.GetByRestaurantPublicAsync(restaurant.Id, onlyAvailable: false, cancellationToken: cancellationToken);

        var productsByCategory = allProducts
            .GroupBy(p => p.CategoryId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var menuCategories = categories
            .Select(c => new PublicMenuCategoryDto(
                c.Id,
                c.Name,
                c.ImageUrl,
                (productsByCategory.TryGetValue(c.Id, out var products)
                    ? products
                    : [])
                .Select(p => new PublicMenuProductDto(
                    p.Id, p.Name, p.Description,
                    p.Price.Amount, p.Price.Currency,
                    p.ImageUrl,
                    p.Allergens,
                    p.Tags.Select(t => ToCamelCase(t.ToString())).ToList().AsReadOnly(),
                    p.IsAvailable,
                    p.PreparationMinutes,
                    ProductOptionGroupDto.From(p.OptionGroups)))
                .ToList()
                .AsReadOnly()))
            .ToList()
            .AsReadOnly();

        var activePromotions = await _promotionRepository.GetActiveByRestaurantAsync(restaurant.Id, cancellationToken);
        var promotionDtos = activePromotions
            .Select(p => new PromotionDto(p.Id, p.Name, p.Description ?? string.Empty))
            .ToList()
            .AsReadOnly();

        var menu = new PublicMenuDto(
            restaurant.Id,
            new RestaurantInfoDto(restaurant.Name, restaurant.LogoUrl, restaurant.CoverUrl, null, restaurant.Settings.UpsellingEnabled),
            menuCategories,
            promotionDtos);

        await _cacheService.SetMenuAsync(request.QrToken, menu, TimeSpan.FromSeconds(30), cancellationToken);

        return menu;
    }

    // Frontend ProductTag union is camelCase ("glutenFree"); the domain enum is
    // PascalCase ("GlutenFree", from ProductTag.ToString()).
    private static string ToCamelCase(string value) =>
        value.Length == 0 ? value : char.ToLowerInvariant(value[0]) + value[1..];
}
