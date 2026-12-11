using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Products.Commands;

public record UpdateStockResult(int? CurrentQuantity, bool IsLowStock, int LowStockThreshold, bool IsAvailable);

// A null quantity stops tracking the product's stock.
public record UpdateStockCommand(Guid ProductId, int? NewQuantity) : ICommand<UpdateStockResult>;

public sealed class UpdateStockCommandValidator : AbstractValidator<UpdateStockCommand>
{
    public UpdateStockCommandValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.NewQuantity).GreaterThanOrEqualTo(0).When(x => x.NewQuantity.HasValue);
    }
}

public sealed class UpdateStockCommandHandler : IRequestHandler<UpdateStockCommand, UpdateStockResult>
{
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMenuNotifier _notifier;

    public UpdateStockCommandHandler(IProductRepository productRepository, IUnitOfWork unitOfWork, IMenuNotifier notifier)
    {
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
    }

    public async Task<UpdateStockResult> Handle(UpdateStockCommand request, CancellationToken cancellationToken)
    {
        var product = await _productRepository.GetByIdAsync(request.ProductId, cancellationToken)
            ?? throw new NotFoundException(nameof(Product), request.ProductId);

        product.SetStock(request.NewQuantity);

        await _productRepository.UpdateAsync(product, cancellationToken);
        _notifier.StaffMenuChanged(product.RestaurantId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new UpdateStockResult(
            product.StockQuantity,
            product.StockQuantity <= Product.LowStockThreshold,
            Product.LowStockThreshold,
            product.IsAvailable);
    }
}
