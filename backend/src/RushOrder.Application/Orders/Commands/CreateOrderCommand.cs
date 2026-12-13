using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Orders.DTOs;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Loyalty;

namespace RushOrder.Application.Orders.Commands;

// --- Input model ---

// Options are sent as ids, never as text: the server prices them and writes the
// labels the kitchen reads, so a client cannot order a full portion at half price.
public record CreateOrderItemInput(
    Guid ProductId,
    int Quantity,
    string? Notes = null,
    IReadOnlyList<Guid>? OptionIds = null);

// --- Command ---

// SignedInCustomerId comes from a verified customer token, never from the request
// body. Only that customer can redeem points, and the order is attributed to them.
// RequestId is made up by a staff terminal: sending it again returns the first order.
public record CreateOrderCommand(
    Guid TableId,
    Guid? CustomerId,
    IReadOnlyList<CreateOrderItemInput> Items,
    string? Notes,
    OrderSource Source,
    int RedeemedPoints = 0,
    Guid? SignedInCustomerId = null,
    Guid? RequestId = null) : ICommand<CreateOrderResult>;

// --- Validator ---

public sealed class CreateOrderCommandValidator : AbstractValidator<CreateOrderCommand>
{
    public CreateOrderCommandValidator()
    {
        RuleFor(x => x.TableId)
            .NotEmpty().WithMessage("TableId is required.");

        RuleFor(x => x.Items)
            .NotEmpty().WithMessage("At least one item is required.");

        RuleFor(x => x.RedeemedPoints)
            .GreaterThanOrEqualTo(0).WithMessage("RedeemedPoints cannot be negative.");

        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.ProductId)
                .NotEmpty().WithMessage("ProductId is required.");
            item.RuleFor(i => i.Quantity)
                .InclusiveBetween(1, 50).WithMessage("Quantity must be between 1 and 50.");
            item.RuleFor(i => i.Notes)
                .MaximumLength(OrderItemPricing.MaxNotesLength)
                .WithMessage($"Notes for the kitchen are at most {OrderItemPricing.MaxNotesLength} characters.");
            item.RuleFor(i => i.OptionIds)
                .Must(ids => ids is null || ids.Count <= OrderItemPricing.MaxOptionIds)
                .WithMessage("Too many options on one item.");
        });
    }
}

// --- Handler ---

public sealed class CreateOrderCommandHandler : IRequestHandler<CreateOrderCommand, CreateOrderResult>
{
    private readonly IOrderRepository _orderRepository;
    private readonly IProductRepository _productRepository;
    private readonly ITableRepository _tableRepository;
    private readonly IRestaurantRepository _restaurantRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentTenantService _tenantService;
    private readonly IOrderVerificationService _verificationService;
    private readonly IPrepTimeService _prepTimeService;
    private readonly ICustomerRepository _customerRepository;
    private readonly IQrSessionContext _session;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IDemoMode _demo;

    public CreateOrderCommandHandler(
        IOrderRepository orderRepository,
        IProductRepository productRepository,
        ITableRepository tableRepository,
        IRestaurantRepository restaurantRepository,
        IUnitOfWork unitOfWork,
        ICurrentTenantService tenantService,
        IOrderVerificationService verificationService,
        IPrepTimeService prepTimeService,
        ICustomerRepository customerRepository,
        IQrSessionContext session,
        ICategoryRepository categoryRepository,
        IDemoMode demo)
    {
        _orderRepository = orderRepository;
        _productRepository = productRepository;
        _tableRepository = tableRepository;
        _restaurantRepository = restaurantRepository;
        _unitOfWork = unitOfWork;
        _tenantService = tenantService;
        _verificationService = verificationService;
        _prepTimeService = prepTimeService;
        _customerRepository = customerRepository;
        _session = session;
        _categoryRepository = categoryRepository;
        _demo = demo;
    }

    public async Task<CreateOrderResult> Handle(CreateOrderCommand request, CancellationToken cancellationToken)
    {
        // Callers are staff or guests holding a table session; both tokens carry the tenant.
        var currentTenant = _tenantService.TenantId
            ?? throw new UnauthorizedAccessException("Creating an order requires a tenant.");

        if (!_session.CanAccessTable(request.TableId))
            throw new ForbiddenAccessException("The table session was issued for a different table.");

        // Ignored for guests: a made-up id must not lead them to someone else's order.
        var requestId = _session.IsGuest ? null : request.RequestId;
        if (requestId is { } id
            && await _orderRepository.FindByClientRequestAsync(currentTenant, id, cancellationToken) is { } placed)
            return new CreateOrderResult(
                placed.Id, placed.OrderNumber, placed.EstimatedReadyAt, _verificationService.GenerateToken(placed.Id));

        var table = await _tableRepository.GetByIdPublicAsync(request.TableId, cancellationToken);
        if (table is null || table.TenantId != currentTenant)
            throw new NotFoundException(nameof(Table), request.TableId);

        var tenantId = table.TenantId;

        // Nobody staffs the public demo: a table its last visitor paid at would wait for cleaning
        // until the nightly reset, so there the next guest's order clears it.
        var demoGuestAtUncleanedTable = table.Status == TableStatus.Cleaning
            && _session.IsGuest && _demo.Enabled && _demo.TenantId == tenantId;

        if (table.Status != TableStatus.Free && table.Status != TableStatus.Occupied && !demoGuestAtUncleanedTable)
            throw new BusinessRuleException($"Table is not available for orders. Current status: {table.Status}.");

        var restaurant = await _restaurantRepository.GetByIdPublicAsync(table.RestaurantId, cancellationToken)
            ?? throw new NotFoundException(nameof(Restaurant), table.RestaurantId);

        var customer = await ResolveSignedInCustomerAsync(request, table.TenantId, cancellationToken);

        var sequenceNumber = await _orderRepository.GetNextSequenceNumberAsync(restaurant.Id, cancellationToken);

        var order = Order.Create(
            tenantId,
            restaurant.Id,
            table.Id,
            sequenceNumber,
            request.Source,
            restaurant.TaxRate,
            restaurant.Currency,
            customer?.Id ?? request.CustomerId,
            notes: request.Notes,
            clientRequestId: requestId);

        var prepTimeItems = new List<PrepTimeItem>();

        foreach (var itemInput in request.Items)
        {
            var product = await _productRepository.GetByIdPublicAsync(itemInput.ProductId, cancellationToken);
            if (product is null || product.RestaurantId != table.RestaurantId)
                throw new NotFoundException(nameof(Product), itemInput.ProductId);

            if (!product.IsAvailable
                || (_session.IsGuest && !await _categoryRepository.IsOnPublicMenuAsync(product.CategoryId, cancellationToken)))
                throw new BusinessRuleException($"Product '{product.Name}' is not available.");

            var priced = OrderItemPricing.PriceFor(product, itemInput.OptionIds);

            order.AddItem(
                product.Id,
                product.Name,
                priced.UnitPrice,
                itemInput.Quantity,
                itemInput.Notes,
                priced.Modifiers,
                priced.OptionIds);

            await OrderStock.TakeAsync(_productRepository, product.Id, itemInput.Quantity, cancellationToken);
            prepTimeItems.Add(new PrepTimeItem(product.Id, product.PreparationMinutes, itemInput.Quantity));
        }

        if (request.RedeemedPoints > 0)
        {
            var max = LoyaltyPolicy.MaxRedeemablePoints(order.Subtotal, customer!.LoyaltyPoints);
            if (request.RedeemedPoints > max)
                throw new BusinessRuleException($"At most {max} points can be redeemed on this order.");

            order.RedeemPoints(request.RedeemedPoints, customer.LoyaltyPoints);
            customer.RedeemPoints(request.RedeemedPoints);
            await _customerRepository.UpdateAsync(customer, cancellationToken);
        }

        var etaMinutes = await _prepTimeService.GetEtaMinutesAsync(restaurant.Id, prepTimeItems, cancellationToken);
        order.SetEstimatedReadyAt(DateTimeOffset.UtcNow.AddMinutes(etaMinutes));

        if (demoGuestAtUncleanedTable) table.MarkClean();

        // Guests ordering from the QR at a free table have sat down without anyone opening it.
        if (table.Status == TableStatus.Free)
        {
            table.MarkOccupied();
            await _tableRepository.UpdateAsync(table, cancellationToken);
        }

        await _orderRepository.AddAsync(order, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var trackingToken = _verificationService.GenerateToken(order.Id);
        return new CreateOrderResult(order.Id, order.OrderNumber, order.EstimatedReadyAt, trackingToken);
    }

    private async Task<Customer?> ResolveSignedInCustomerAsync(
        CreateOrderCommand request, Guid tableTenantId, CancellationToken cancellationToken)
    {
        if (request.SignedInCustomerId is not { } customerId)
        {
            if (request.RedeemedPoints > 0)
                throw new BusinessRuleException("Sign in to redeem loyalty points.");
            return null;
        }

        var customer = await _customerRepository.GetByIdPublicAsync(customerId, cancellationToken);
        if (customer is null || !customer.HasAccount)
            throw new BusinessRuleException("The signed-in customer no longer exists.");

        // Accounts and points belong to one restaurant group. At another group's
        // table the customer orders as a guest and cannot spend those points.
        if (customer.TenantId != tableTenantId)
        {
            if (request.RedeemedPoints > 0)
                throw new BusinessRuleException("These loyalty points cannot be used at this restaurant.");
            return null;
        }

        return customer;
    }
}
