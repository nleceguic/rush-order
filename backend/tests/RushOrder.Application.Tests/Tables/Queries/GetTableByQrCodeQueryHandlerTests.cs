using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Tables.Queries;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Tests.Tables.Queries;

public sealed class GetTableByQrCodeQueryHandlerTests
{
    private readonly Mock<ITableQrResolver> _qrResolver = new();
    private readonly Mock<ICurrentTenantService> _tenant = new();
    private readonly Mock<ITableRepository> _tableRepo = new();
    private readonly Mock<IRestaurantRepository> _restaurantRepo = new();
    private readonly Mock<IJwtTokenService> _tokenService = new();

    private readonly GetTableByQrCodeQueryHandler _handler;

    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid RestaurantId = Guid.NewGuid();
    private static readonly DateTimeOffset SessionExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30);

    public GetTableByQrCodeQueryHandlerTests()
    {
        _handler = new GetTableByQrCodeQueryHandler(
            _qrResolver.Object, _tenant.Object, _tableRepo.Object, _restaurantRepo.Object, _tokenService.Object);

        _tokenService.Setup(s => s.GenerateQrSessionToken(It.IsAny<Table>()))
            .Returns(new AccessTokenResult("session-token", "jti", SessionExpiresAt));
    }

    [Fact]
    public async Task Handle_InvalidQrCode_ReturnsNull()
    {
        _qrResolver.Setup(r => r.ResolveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((QrTableReference?)null);

        var result = await _handler.Handle(new GetTableByQrCodeQuery("INVALID_QR"), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task Handle_InactiveRestaurant_ReturnsNull()
    {
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);
        var restaurant = Restaurant.Create(TenantId, "El Restaurante", "Calle 1", "+34600000000", "test@r.com");
        restaurant.Deactivate();

        ResolvesTo(table);
        _restaurantRepo.Setup(r => r.GetByIdAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(restaurant);

        var result = await _handler.Handle(new GetTableByQrCodeQuery(table.QrCode), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task Handle_RestaurantNotFound_ReturnsNull()
    {
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);

        ResolvesTo(table);
        _restaurantRepo.Setup(r => r.GetByIdAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Restaurant?)null);

        var result = await _handler.Handle(new GetTableByQrCodeQuery(table.QrCode), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task Handle_ValidQrCode_ReturnsTableAndRestaurantData()
    {
        var table = Table.Create(TenantId, RestaurantId, "Mesa 5", 4, "Terraza");
        var restaurant = Restaurant.Create(
            TenantId, "El Restaurante", "Calle 1", "+34600000000", "test@r.com", taxRate: 0.10m);

        ResolvesTo(table);
        _restaurantRepo.Setup(r => r.GetByIdAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(restaurant);

        var result = await _handler.Handle(new GetTableByQrCodeQuery(table.QrCode), CancellationToken.None);

        result.Should().NotBeNull();
        result!.TableId.Should().Be(table.Id);
        result.Name.Should().Be("Mesa 5");
        result.Capacity.Should().Be(4);
        result.Zone.Should().Be("Terraza");
        result.RestaurantId.Should().Be(restaurant.Id);
        result.RestaurantName.Should().Be("El Restaurante");
        result.Currency.Should().Be(restaurant.Currency);
        result.UpsellingEnabled.Should().Be(restaurant.Settings.UpsellingEnabled);
        result.AvailableLocales.Should().Contain("es");
        result.VatRate.Should().Be(0.10m);
    }

    // The customer app splits prices into base and VAT from this value, so it must
    // stay a fraction (0.10), never a percentage (10), under the camelCase name vatRate.
    [Theory]
    [InlineData("0.10")]
    [InlineData("0.21")]
    [InlineData("0.04")]
    [InlineData("0")]
    public async Task Handle_ValidQrCode_ReturnsVatRateAsFraction(string taxRateText)
    {
        var taxRate = decimal.Parse(taxRateText, CultureInfo.InvariantCulture);
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);
        var restaurant = Restaurant.Create(
            TenantId, "El Restaurante", "Calle 1", "+34600000000", "test@r.com", taxRate: taxRate);

        ResolvesTo(table);
        _restaurantRepo.Setup(r => r.GetByIdAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(restaurant);

        var result = await _handler.Handle(new GetTableByQrCodeQuery(table.QrCode), CancellationToken.None);

        result!.VatRate.Should().Be(taxRate).And.BeInRange(0m, 1m);

        var json = JsonSerializer.SerializeToElement(result, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        json.GetProperty("vatRate").GetDecimal().Should().Be(taxRate);
    }

    [Fact]
    public async Task Handle_RestaurantWithoutStripeAccount_OnlinePaymentDisabled()
    {
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);
        var restaurant = Restaurant.Create(TenantId, "El Restaurante", "Calle 1", "+34600000000", "test@r.com");

        ResolvesTo(table);
        _restaurantRepo.Setup(r => r.GetByIdAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(restaurant);

        var result = await _handler.Handle(new GetTableByQrCodeQuery(table.QrCode), CancellationToken.None);

        result!.OnlinePaymentEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_RestaurantWithStripeAccount_OnlinePaymentEnabled()
    {
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);
        var restaurant = Restaurant.Create(TenantId, "El Restaurante", "Calle 1", "+34600000000", "test@r.com");
        restaurant.SetStripeAccountId("acct_123");

        ResolvesTo(table);
        _restaurantRepo.Setup(r => r.GetByIdAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(restaurant);

        var result = await _handler.Handle(new GetTableByQrCodeQuery(table.QrCode), CancellationToken.None);

        result!.OnlinePaymentEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_ValidQrCode_ReturnsDescriptionTimezoneAndKitchenHours()
    {
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);
        var restaurant = Restaurant.Create(
            TenantId, "El Restaurante", "Calle 1", "+34600000000", "test@r.com", timezone: "Europe/Lisbon");
        restaurant.SetDescription("  Cocina de mercado y tapas ");
        restaurant.UpdateSettings(restaurant.Settings with
        {
            OpeningTime = "12:00", ClosingTime = "00:30", KitchenOpeningTime = "13:00", KitchenClosingTime = "23:30",
        });

        ResolvesTo(table);
        _restaurantRepo.Setup(r => r.GetByIdAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(restaurant);

        var result = await _handler.Handle(new GetTableByQrCodeQuery(table.QrCode), CancellationToken.None);

        result!.Description.Should().Be("Cocina de mercado y tapas");
        result.Timezone.Should().Be("Europe/Lisbon");
        result.KitchenOpensAt.Should().Be("13:00");
        result.KitchenClosesAt.Should().Be("23:30");
    }

    [Fact]
    public async Task Handle_RestaurantWithoutKitchenHoursOrDescription_FallsBackToOpeningHours()
    {
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);
        var restaurant = Restaurant.Create(TenantId, "El Restaurante", "Calle 1", "+34600000000", "test@r.com");
        restaurant.SetDescription("   ");

        ResolvesTo(table);
        _restaurantRepo.Setup(r => r.GetByIdAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(restaurant);

        var result = await _handler.Handle(new GetTableByQrCodeQuery(table.QrCode), CancellationToken.None);

        result!.Description.Should().BeNull();
        result.KitchenOpensAt.Should().Be(restaurant.Settings.OpeningTime);
        result.KitchenClosesAt.Should().Be(restaurant.Settings.ClosingTime);
    }

    [Fact]
    public async Task Handle_ValidQrCode_BindsTheTableTenantAndIssuesASession()
    {
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);
        var restaurant = Restaurant.Create(TenantId, "El Restaurante", "Calle 1", "+34600000000", "test@r.com");

        ResolvesTo(table);
        _restaurantRepo.Setup(r => r.GetByIdAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(restaurant);

        var result = await _handler.Handle(new GetTableByQrCodeQuery(table.QrCode), CancellationToken.None);

        _tenant.Verify(t => t.BindTenant(TenantId), Times.Once);
        _tokenService.Verify(s => s.GenerateQrSessionToken(table), Times.Once);
        result!.SessionToken.Should().Be("session-token");
        result.SessionExpiresAt.Should().Be(SessionExpiresAt);
    }

    [Fact]
    public async Task Handle_QrCodeOfAnotherTenant_WhileAuthenticatedAsStaff_ReturnsNull()
    {
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);
        ResolvesTo(table);
        _tenant.SetupGet(t => t.TenantId).Returns(Guid.NewGuid());

        var result = await _handler.Handle(new GetTableByQrCodeQuery(table.QrCode), CancellationToken.None);

        result.Should().BeNull();
        _tenant.Verify(t => t.BindTenant(It.IsAny<Guid>()), Times.Never);
        _tokenService.Verify(s => s.GenerateQrSessionToken(It.IsAny<Table>()), Times.Never);
    }

    private void ResolvesTo(Table table)
    {
        _qrResolver.Setup(r => r.ResolveAsync(table.QrCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QrTableReference(table.TenantId, table.RestaurantId, table.Id));
        _tableRepo.Setup(r => r.GetByIdAsync(table.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(table);
    }
}
