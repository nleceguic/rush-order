using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Orders.Commands;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Domain.ValueObjects;

namespace RushOrder.Application.Tests.Orders.Commands;

public sealed class CreateOrderCommandHandlerTests
{
    private readonly Mock<IOrderRepository> _orderRepo = new();
    private readonly Mock<IProductRepository> _productRepo = new();
    private readonly Mock<ITableRepository> _tableRepo = new();
    private readonly Mock<IRestaurantRepository> _restaurantRepo = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ICurrentTenantService> _tenantService = new();
    private readonly Mock<IOrderVerificationService> _verificationService = new();
    private readonly Mock<IPrepTimeService> _prepTimeService = new();
    private readonly Mock<ICustomerRepository> _customerRepo = new();
    private readonly Mock<IQrSessionContext> _session = new();
    private readonly Mock<ICategoryRepository> _categoryRepo = new();
    private readonly Mock<IDemoMode> _demo = new();

    private readonly CreateOrderCommandHandler _handler;

    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid RestaurantId = Guid.NewGuid();
    private static readonly Guid TableId = Guid.NewGuid();
    private static readonly Guid CategoryId = Guid.NewGuid();
    private static readonly Guid ProductId = Guid.NewGuid();

    public CreateOrderCommandHandlerTests()
    {
        _verificationService
            .Setup(s => s.GenerateToken(It.IsAny<Guid>()))
            .Returns("test-tracking-token");

        _prepTimeService
            .Setup(s => s.GetEtaMinutesAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<PrepTimeItem>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(15);

        _categoryRepo
            .Setup(r => r.IsOnPublicMenuAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        _handler = new CreateOrderCommandHandler(
            _orderRepo.Object,
            _productRepo.Object,
            _tableRepo.Object,
            _restaurantRepo.Object,
            _unitOfWork.Object,
            _tenantService.Object,
            _verificationService.Object,
            _prepTimeService.Object,
            _customerRepo.Object,
            _session.Object,
            _categoryRepo.Object,
            _demo.Object);
    }

    // --- helpers ---

    private Table BuildTable(TableStatus status = TableStatus.Free)
        => Table.Create(TenantId, RestaurantId, "Mesa 1", 4, "Terraza");

    private Restaurant BuildRestaurant()
        => Restaurant.Create(TenantId, "El Restaurante", "Calle Mayor 1", "+34600000000",
            "test@restaurant.com", 0.10m, "Europe/Madrid", "EUR");

    private Product BuildProduct(bool isAvailable = true)
    {
        var product = Product.Create(TenantId, RestaurantId, CategoryId, "Agua Mineral",
            new Money(1.50m, "EUR"));
        if (!isAvailable) product.SetAvailability(false);
        return product;
    }

    private CreateOrderCommand BuildCommand(
        Guid? productId = null, int quantity = 2, int redeemedPoints = 0, Guid? signedInCustomerId = null)
        => new(
            TableId,
            CustomerId: null,
            Items: [new CreateOrderItemInput(productId ?? ProductId, quantity, "sin hielo")],
            Notes: "mesa exterior",
            Source: OrderSource.Manual,
            RedeemedPoints: redeemedPoints,
            SignedInCustomerId: signedInCustomerId);

    private Customer SetupSignedInCustomer(int points, Guid? tenantId = null)
    {
        var customer = Customer.Create(tenantId ?? TenantId, "device-1");
        customer.OpenAccount("ana@example.com", "Ana López", "hash");
        if (points > 0) customer.AddLoyaltyPoints(points);
        _customerRepo.Setup(r => r.GetByIdPublicAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);
        return customer;
    }


    private void SetupHappyPath(Table? table = null, Restaurant? restaurant = null, Product? product = null)
    {
        _tenantService.Setup(s => s.TenantId).Returns(TenantId);
        _tableRepo.Setup(r => r.GetByIdPublicAsync(TableId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(table ?? BuildTable());
        _restaurantRepo.Setup(r => r.GetByIdPublicAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(restaurant ?? BuildRestaurant());
        _productRepo.Setup(r => r.GetByIdPublicAsync(ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(product ?? BuildProduct());
        _orderRepo.Setup(r => r.GetNextSequenceNumberAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        _orderRepo.Setup(r => r.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Order o, CancellationToken _) => o);
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
    }

    // --- tests ---

    [Fact]
    public async Task Handle_ValidCommand_ReturnsResultWithOrderNumber()
    {
        SetupHappyPath();

        var result = await _handler.Handle(BuildCommand(), CancellationToken.None);

        result.OrderId.Should().NotBeEmpty();
        result.OrderNumber.Should().MatchRegex(@"^#\d{4}-\d{4}$");
        _orderRepo.Verify(r => r.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_DishWithStock_TakesTheOrderedPortions()
    {
        var product = BuildProduct();
        product.EnableStockTracking(10);
        SetupHappyPath(product: product);
        _productRepo.Setup(r => r.GetByIdAsync(product.Id, It.IsAny<CancellationToken>())).ReturnsAsync(product);

        await _handler.Handle(BuildCommand(quantity: 3), CancellationToken.None);

        product.StockQuantity.Should().Be(7);
    }

    [Fact]
    public async Task Handle_MorePortionsThanLeft_IsRefusedWithoutSaving()
    {
        var product = BuildProduct();
        product.EnableStockTracking(1);
        SetupHappyPath(product: product);
        _productRepo.Setup(r => r.GetByIdAsync(product.Id, It.IsAny<CancellationToken>())).ReturnsAsync(product);

        var act = () => _handler.Handle(BuildCommand(quantity: 2), CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.Code.Should().Be("order.out_of_stock");
        product.StockQuantity.Should().Be(1);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_FreeTable_BecomesOccupied()
    {
        var table = BuildTable();
        SetupHappyPath(table);

        await _handler.Handle(BuildCommand(), CancellationToken.None);

        table.Status.Should().Be(TableStatus.Occupied);
        table.OccupiedSince.Should().NotBeNull();
        _tableRepo.Verify(r => r.UpdateAsync(table, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_OccupiedTable_KeepsItsSeatingTime()
    {
        var table = BuildTable();
        table.Open(3, null);
        var since = table.OccupiedSince;
        SetupHappyPath(table);

        await _handler.Handle(BuildCommand(), CancellationToken.None);

        table.OccupiedSince.Should().Be(since);
        table.GuestCount.Should().Be(3);
        _tableRepo.Verify(r => r.UpdateAsync(It.IsAny<Table>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ValidCommand_OrderHasCorrectItemsAndTotals()
    {
        SetupHappyPath();
        Order? captured = null;
        _orderRepo.Setup(r => r.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()))
            .Callback<Order, CancellationToken>((o, _) => captured = o)
            .ReturnsAsync((Order o, CancellationToken _) => o);

        await _handler.Handle(BuildCommand(quantity: 3), CancellationToken.None);

        captured.Should().NotBeNull();
        captured!.Items.Should().HaveCount(1);
        captured.Items[0].Quantity.Should().Be(3);
        captured.Items[0].Name.Should().Be("Agua Mineral");
        captured.Total.Amount.Should().Be(4.50m); // 3 * 1.50, VAT included in the price
    }

    private static Product BuildProductWithPortions(out Guid full, out Guid egg)
    {
        var product = Product.Create(TenantId, RestaurantId, CategoryId, "Croquetas", new Money(8.50m, "EUR"));
        full = Guid.NewGuid();
        egg = Guid.NewGuid();
        product.SetOptionGroups(
        [
            new(null, "Ración", OptionSelection.Single, true, null,
                [new(null, "Media ración", 0m), new(full, "Ración", 7.00m)]),
            new(null, "Extras", OptionSelection.Multiple, false, null, [new(egg, "Huevo", 1.20m)]),
        ]);
        return product;
    }

    [Fact]
    public async Task Handle_ItemWithOptions_ChargesTheSupplementsAndLabelsThemForTheKitchen()
    {
        var product = BuildProductWithPortions(out var full, out var egg);
        SetupHappyPath(product: product);
        Order? captured = null;
        _orderRepo.Setup(r => r.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()))
            .Callback<Order, CancellationToken>((o, _) => captured = o)
            .ReturnsAsync((Order o, CancellationToken _) => o);

        var command = BuildCommand() with
        {
            Items = [new CreateOrderItemInput(ProductId, 2, "bien fritas", [egg, full])],
        };
        await _handler.Handle(command, CancellationToken.None);

        var item = captured!.Items.Should().ContainSingle().Subject;
        item.UnitPrice.Amount.Should().Be(16.70m);
        item.Modifiers.Should().Equal("Ración: Ración", "Extras: Huevo");
        item.OptionIds.Should().Equal(full, egg);
        captured.Total.Amount.Should().Be(33.40m);
    }

    [Fact]
    public async Task Handle_ItemMissingARequiredOption_ThrowsBusinessRuleException()
    {
        SetupHappyPath(product: BuildProductWithPortions(out _, out var egg));

        var command = BuildCommand() with { Items = [new CreateOrderItemInput(ProductId, 1, null, [egg])] };
        var act = () => _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*Ración*");
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Validator_KitchenNoteLongerThan140Characters_Fails()
    {
        var command = BuildCommand() with
        {
            Items = [new CreateOrderItemInput(ProductId, 1, new string('a', 141))],
        };

        var result = new CreateOrderCommandValidator().Validate(command);

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_WithoutTenant_ThrowsUnauthorizedAccessException()
    {
        SetupHappyPath();
        _tenantService.Setup(s => s.TenantId).Returns((Guid?)null);

        var act = () => _handler.Handle(BuildCommand(), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
        _orderRepo.Verify(r => r.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_GuestSessionForThisTable_CreatesTheOrder()
    {
        SetupHappyPath();
        _session.SetupGet(s => s.IsGuest).Returns(true);
        _session.SetupGet(s => s.TableId).Returns(TableId);

        var result = await _handler.Handle(BuildCommand(), CancellationToken.None);

        result.OrderNumber.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Handle_GuestSessionForAnotherTable_ThrowsForbiddenAccessException()
    {
        SetupHappyPath();
        _session.SetupGet(s => s.IsGuest).Returns(true);
        _session.SetupGet(s => s.TableId).Returns(Guid.NewGuid());

        var act = () => _handler.Handle(BuildCommand(), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
        _orderRepo.Verify(r => r.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_TableFromAnotherTenant_ThrowsNotFoundException()
    {
        SetupHappyPath();
        _tenantService.Setup(s => s.TenantId).Returns(Guid.NewGuid());

        var act = () => _handler.Handle(BuildCommand(), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("*Table*");
    }

    [Fact]
    public async Task Handle_ProductFromAnotherRestaurant_ThrowsNotFoundException()
    {
        var foreignProduct = Product.Create(TenantId, Guid.NewGuid(), CategoryId, "Ajeno",
            new Money(2.00m, "EUR"));
        SetupHappyPath(product: foreignProduct);

        var act = () => _handler.Handle(BuildCommand(), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("*Product*");
    }

    [Fact]
    public async Task Handle_TableNotFound_ThrowsNotFoundException()
    {
        _tenantService.Setup(s => s.TenantId).Returns(TenantId);
        _tableRepo.Setup(r => r.GetByIdPublicAsync(TableId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Table?)null);

        var act = () => _handler.Handle(BuildCommand(), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("*Table*");
    }

    [Fact]
    public async Task Handle_TableInCleaningStatus_ThrowsBusinessRuleException()
    {
        _tenantService.Setup(s => s.TenantId).Returns(TenantId);
        var table = Table.Create(TenantId, RestaurantId, "Mesa 1", 4);
        table.MarkCleaning();
        _tableRepo.Setup(r => r.GetByIdPublicAsync(TableId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(table);

        var act = () => _handler.Handle(BuildCommand(), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*not available*");
    }

    [Fact]
    public async Task Handle_DemoGuestAtATableWaitingForCleaning_ClearsItAndOrders()
    {
        var table = BuildTable();
        table.MarkCleaning();
        SetupHappyPath(table);
        SetupDemoGuest(demoTenant: TenantId);

        await _handler.Handle(BuildCommand(), CancellationToken.None);

        table.Status.Should().Be(TableStatus.Occupied);
        _orderRepo.Verify(r => r.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_GuestAtATableWaitingForCleaningOutsideTheDemo_IsRefused()
    {
        var table = BuildTable();
        table.MarkCleaning();
        SetupHappyPath(table);
        SetupDemoGuest(demoTenant: Guid.NewGuid());

        var act = () => _handler.Handle(BuildCommand(), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*not available*");
        table.Status.Should().Be(TableStatus.Cleaning);
    }

    [Fact]
    public async Task Handle_DemoStaffAtATableWaitingForCleaning_IsRefused()
    {
        var table = BuildTable();
        table.MarkCleaning();
        SetupHappyPath(table);
        _demo.SetupGet(d => d.Enabled).Returns(true);
        _demo.SetupGet(d => d.TenantId).Returns(TenantId);

        var act = () => _handler.Handle(BuildCommand(), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*not available*");
    }

    private void SetupDemoGuest(Guid demoTenant)
    {
        _demo.SetupGet(d => d.Enabled).Returns(true);
        _demo.SetupGet(d => d.TenantId).Returns(demoTenant);
        _session.SetupGet(s => s.IsGuest).Returns(true);
        _session.SetupGet(s => s.TableId).Returns(TableId);
    }

    [Fact]
    public async Task Handle_RestaurantNotFound_ThrowsNotFoundException()
    {
        _tenantService.Setup(s => s.TenantId).Returns(TenantId);
        _tableRepo.Setup(r => r.GetByIdPublicAsync(TableId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildTable());
        _restaurantRepo.Setup(r => r.GetByIdPublicAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Restaurant?)null);

        var act = () => _handler.Handle(BuildCommand(), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("*Restaurant*");
    }

    [Fact]
    public async Task Handle_ProductNotFound_ThrowsNotFoundException()
    {
        _tenantService.Setup(s => s.TenantId).Returns(TenantId);
        _tableRepo.Setup(r => r.GetByIdPublicAsync(TableId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildTable());
        _restaurantRepo.Setup(r => r.GetByIdPublicAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildRestaurant());
        _productRepo.Setup(r => r.GetByIdPublicAsync(ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Product?)null);
        _orderRepo.Setup(r => r.GetNextSequenceNumberAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var act = () => _handler.Handle(BuildCommand(), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("*Product*");
    }

    [Fact]
    public async Task Handle_UnavailableProduct_ThrowsBusinessRuleException()
    {
        _tenantService.Setup(s => s.TenantId).Returns(TenantId);
        _tableRepo.Setup(r => r.GetByIdPublicAsync(TableId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildTable());
        _restaurantRepo.Setup(r => r.GetByIdPublicAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildRestaurant());
        _productRepo.Setup(r => r.GetByIdPublicAsync(ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildProduct(isAvailable: false));
        _orderRepo.Setup(r => r.GetNextSequenceNumberAsync(RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var act = () => _handler.Handle(BuildCommand(), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*not available*");
    }

    [Fact]
    public async Task Handle_MultipleItems_AllAddedToOrder()
    {
        var productId2 = Guid.NewGuid();
        var product2 = Product.Create(TenantId, RestaurantId, CategoryId, "Café",
            new Money(1.20m, "EUR"));

        SetupHappyPath();
        _productRepo.Setup(r => r.GetByIdPublicAsync(productId2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(product2);

        var command = new CreateOrderCommand(
            TableId,
            CustomerId: null,
            Items:
            [
                new CreateOrderItemInput(ProductId, 2),
                new CreateOrderItemInput(productId2, 1)
            ],
            Notes: null,
            Source: OrderSource.QR);

        Order? captured = null;
        _orderRepo.Setup(r => r.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()))
            .Callback<Order, CancellationToken>((o, _) => captured = o)
            .ReturnsAsync((Order o, CancellationToken _) => o);

        await _handler.Handle(command, CancellationToken.None);

        captured!.Items.Should().HaveCount(2);
    }

    // --- loyalty points ---

    [Fact]
    public async Task Handle_SignedInCustomerRedeemsPoints_DiscountsTheOrderAndSpendsThePoints()
    {
        SetupHappyPath();
        var customer = SetupSignedInCustomer(points: 1000);
        Order? captured = null;
        _orderRepo.Setup(r => r.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()))
            .Callback<Order, CancellationToken>((o, _) => captured = o)
            .ReturnsAsync((Order o, CancellationToken _) => o);

        // 10 x 1.50 = 15.00 EUR; 200 points = 2.00 EUR, under the 20 % cap of 3.00 EUR
        await _handler.Handle(BuildCommand(quantity: 10, redeemedPoints: 200, signedInCustomerId: customer.Id),
            CancellationToken.None);

        captured!.CustomerId.Should().Be(customer.Id);
        captured.RedeemedPoints.Should().Be(200);
        captured.DiscountAmount.Amount.Should().Be(2.00m);
        captured.Total.Amount.Should().Be(13.00m);
        customer.LoyaltyPoints.Should().Be(800);
        _customerRepo.Verify(r => r.UpdateAsync(customer, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_PointsWithoutSignedInCustomer_IsRejected()
    {
        SetupHappyPath();

        var act = () => _handler.Handle(BuildCommand(redeemedPoints: 10), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>();
        _orderRepo.Verify(r => r.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_PointsAboveThePolicyCap_AreRejectedAndTheBalanceIsKept()
    {
        SetupHappyPath();
        var customer = SetupSignedInCustomer(points: 1000);

        // 10 x 1.50 = 15.00 EUR → at most 300 points
        var act = () => _handler.Handle(
            BuildCommand(quantity: 10, redeemedPoints: 301, signedInCustomerId: customer.Id), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>();
        customer.LoyaltyPoints.Should().Be(1000);
    }

    [Fact]
    public async Task Handle_CustomerOfAnotherRestaurantGroup_CannotSpendPointsHere()
    {
        SetupHappyPath();
        var customer = SetupSignedInCustomer(points: 1000, tenantId: Guid.NewGuid());

        var act = () => _handler.Handle(
            BuildCommand(quantity: 10, redeemedPoints: 100, signedInCustomerId: customer.Id), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>();
        customer.LoyaltyPoints.Should().Be(1000);
    }

    [Fact]
    public async Task Handle_CustomerOfAnotherRestaurantGroup_WithoutPoints_OrdersAsAGuest()
    {
        SetupHappyPath();
        var customer = SetupSignedInCustomer(points: 0, tenantId: Guid.NewGuid());
        Order? captured = null;
        _orderRepo.Setup(r => r.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()))
            .Callback<Order, CancellationToken>((o, _) => captured = o)
            .ReturnsAsync((Order o, CancellationToken _) => o);

        await _handler.Handle(BuildCommand(signedInCustomerId: customer.Id), CancellationToken.None);

        captured!.CustomerId.Should().BeNull();
        captured.TenantId.Should().Be(TenantId);
    }
}
