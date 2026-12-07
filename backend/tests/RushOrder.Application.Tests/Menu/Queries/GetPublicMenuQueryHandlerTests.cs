using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Menu.DTOs;
using RushOrder.Application.Menu.EventHandlers;
using RushOrder.Application.Menu.Queries;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Events;
using RushOrder.Domain.ValueObjects;

namespace RushOrder.Application.Tests.Menu.Queries;

public sealed class GetPublicMenuQueryHandlerTests
{
    private readonly Mock<ITableQrResolver> _qrResolver = new();
    private readonly Mock<ICurrentTenantService> _tenant = new();
    private readonly Mock<ITableRepository> _tableRepo = new();
    private readonly Mock<IRestaurantRepository> _restaurantRepo = new();
    private readonly Mock<ICategoryRepository> _categoryRepo = new();
    private readonly Mock<IProductRepository> _productRepo = new();
    private readonly Mock<IPromotionRepository> _promotionRepo = new();
    private readonly Mock<IMenuCacheService> _cacheService = new();

    private readonly GetPublicMenuQueryHandler _handler;

    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid RestaurantId = Guid.NewGuid();

    public GetPublicMenuQueryHandlerTests()
    {
        _handler = new GetPublicMenuQueryHandler(
            _qrResolver.Object,
            _tenant.Object,
            _tableRepo.Object,
            _restaurantRepo.Object,
            _categoryRepo.Object,
            _productRepo.Object,
            _promotionRepo.Object,
            _cacheService.Object);
    }

    [Fact]
    public async Task Handle_InvalidQrToken_ReturnsNull()
    {
        _cacheService.Setup(c => c.GetMenuAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PublicMenuDto?)null);
        _qrResolver.Setup(r => r.ResolveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((QrTableReference?)null);

        var result = await _handler.Handle(new GetPublicMenuQuery("INVALID_QR"), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task Handle_InactiveRestaurant_ReturnsNull()
    {
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);
        var restaurant = Restaurant.Create(TenantId, "El Restaurante", "Calle 1", "+34600000000", "test@r.com");
        restaurant.Deactivate();

        _cacheService.Setup(c => c.GetMenuAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PublicMenuDto?)null);
        ResolvesTo(table);
        _restaurantRepo.Setup(r => r.GetByIdPublicAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(restaurant);

        var result = await _handler.Handle(new GetPublicMenuQuery(table.QrCode), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task Handle_CacheHit_ReturnsCachedMenuWithoutDbAccess()
    {
        var cachedMenu = new PublicMenuDto(
            RestaurantId,
            new RestaurantInfoDto("Test", null, null, null),
            [],
            []);

        _cacheService.Setup(c => c.GetMenuAsync("QR001", It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedMenu);

        var result = await _handler.Handle(new GetPublicMenuQuery("QR001"), CancellationToken.None);

        result.Should().Be(cachedMenu);
        _qrResolver.Verify(r => r.ResolveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ValidQrToken_BuildsAndCachesMenu()
    {
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);
        var restaurant = Restaurant.Create(TenantId, "El Restaurante", "Calle 1", "+34600000000", "test@r.com");

        _cacheService.Setup(c => c.GetMenuAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PublicMenuDto?)null);
        ResolvesTo(table);
        _restaurantRepo.Setup(r => r.GetByIdPublicAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(restaurant);
        _categoryRepo.Setup(r => r.GetByRestaurantPublicAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Category>());
        _productRepo.Setup(r => r.GetByRestaurantPublicAsync(It.IsAny<Guid>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Product>());
        _promotionRepo.Setup(r => r.GetActiveByRestaurantAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Promotion>());

        var result = await _handler.Handle(new GetPublicMenuQuery(table.QrCode), CancellationToken.None);

        result.Should().NotBeNull();
        result!.Restaurant.Name.Should().Be("El Restaurante");
        result.ActivePromotions.Should().BeEmpty();
        _cacheService.Verify(c => c.SetMenuAsync(
            table.QrCode,
            It.IsAny<PublicMenuDto>(),
            TimeSpan.FromSeconds(30),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ValidQrToken_PopulatesActivePromotionsFromRepository()
    {
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);
        var restaurant = Restaurant.Create(TenantId, "El Restaurante", "Calle 1", "+34600000000", "test@r.com");
        var promotion = Promotion.Create(
            TenantId, RestaurantId, "2x1 en cañas", "Toda la tarde",
            DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

        _cacheService.Setup(c => c.GetMenuAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PublicMenuDto?)null);
        ResolvesTo(table);
        _restaurantRepo.Setup(r => r.GetByIdPublicAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(restaurant);
        _categoryRepo.Setup(r => r.GetByRestaurantPublicAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Category>());
        _productRepo.Setup(r => r.GetByRestaurantPublicAsync(It.IsAny<Guid>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Product>());
        _promotionRepo.Setup(r => r.GetActiveByRestaurantAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Promotion> { promotion });

        var result = await _handler.Handle(new GetPublicMenuQuery(table.QrCode), CancellationToken.None);

        result.Should().NotBeNull();
        result!.ActivePromotions.Should().ContainSingle(p =>
            p.Id == promotion.Id && p.Name == "2x1 en cañas" && p.Description == "Toda la tarde");
    }

    [Fact]
    public async Task Handle_ValidQrToken_KeepsSoldOutProductsFlaggedAsUnavailable()
    {
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);
        var restaurant = Restaurant.Create(TenantId, "El Restaurante", "Calle 1", "+34600000000", "test@r.com");
        var category = Category.Create(TenantId, RestaurantId, "Entrantes");
        var soldOut = Product.Create(TenantId, RestaurantId, category.Id, "Croquetas", new Money(8.50m, "EUR"));
        soldOut.SetAvailability(false);

        _cacheService.Setup(c => c.GetMenuAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PublicMenuDto?)null);
        ResolvesTo(table);
        _restaurantRepo.Setup(r => r.GetByIdPublicAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(restaurant);
        _categoryRepo.Setup(r => r.GetByRestaurantPublicAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Category> { category });
        _productRepo.Setup(r => r.GetByRestaurantPublicAsync(It.IsAny<Guid>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Product> { soldOut });
        _promotionRepo.Setup(r => r.GetActiveByRestaurantAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Promotion>());

        var result = await _handler.Handle(new GetPublicMenuQuery(table.QrCode), CancellationToken.None);

        result!.Categories.Should().ContainSingle()
            .Which.Products.Should().ContainSingle(p => p.Id == soldOut.Id && !p.IsAvailable);
    }

    [Fact]
    public async Task Handle_ValidQrToken_BindsTheTableTenantBeforeReadingTheMenu()
    {
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);
        var restaurant = Restaurant.Create(TenantId, "El Restaurante", "Calle 1", "+34600000000", "test@r.com");

        _cacheService.Setup(c => c.GetMenuAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PublicMenuDto?)null);
        ResolvesTo(table);
        _restaurantRepo.Setup(r => r.GetByIdPublicAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(restaurant);
        _categoryRepo.Setup(r => r.GetByRestaurantPublicAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Category>());
        _productRepo.Setup(r => r.GetByRestaurantPublicAsync(It.IsAny<Guid>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Product>());
        _promotionRepo.Setup(r => r.GetActiveByRestaurantAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Promotion>());

        await _handler.Handle(new GetPublicMenuQuery(table.QrCode), CancellationToken.None);

        _tenant.Verify(t => t.BindTenant(TenantId), Times.Once);
    }

    private void ResolvesTo(Table table)
    {
        _qrResolver.Setup(r => r.ResolveAsync(table.QrCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QrTableReference(table.TenantId, table.RestaurantId, table.Id));
        _tableRepo.Setup(r => r.GetByIdAsync(table.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(table);
    }
}
