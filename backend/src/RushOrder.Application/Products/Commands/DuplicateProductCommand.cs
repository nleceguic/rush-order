using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Domain.ValueObjects;

namespace RushOrder.Application.Products.Commands;

public record DuplicateProductCommand(Guid ProductId, string NewName) : ICommand<Guid>;

public sealed class DuplicateProductCommandValidator : AbstractValidator<DuplicateProductCommand>
{
    public DuplicateProductCommandValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.NewName).NotEmpty().MaximumLength(200);
    }
}

public sealed class DuplicateProductCommandHandler : IRequestHandler<DuplicateProductCommand, Guid>
{
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMenuNotifier _notifier;

    public DuplicateProductCommandHandler(IProductRepository productRepository, IUnitOfWork unitOfWork, IMenuNotifier notifier)
    {
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
    }

    public async Task<Guid> Handle(DuplicateProductCommand request, CancellationToken cancellationToken)
    {
        var source = await _productRepository.GetByIdAsync(request.ProductId, cancellationToken)
            ?? throw new NotFoundException(nameof(Product), request.ProductId);

        // Its own copy: the price belongs to one product row.
        var price = new Money(source.Price.Amount, source.Price.Currency);
        var duplicate = Product.Create(
            source.TenantId,
            source.RestaurantId,
            source.CategoryId,
            request.NewName,
            price,
            source.PreparationMinutes);

        duplicate.UpdateDetails(request.NewName, source.Description, price, source.PreparationMinutes);
        duplicate.SetImage(source.ImageUrl);
        duplicate.SetSortOrder(source.SortOrder + 1);

        foreach (var allergen in source.Allergens)
            duplicate.AddAllergen(allergen);

        foreach (var tag in source.Tags)
            duplicate.AddTag(tag);

        // New ids: a guest's cart refers to an option by id alone.
        duplicate.SetOptionGroups(source.OptionGroups.Select(g => new ProductOptionGroupSpec(
            null, g.Name, g.Selection, g.Required, g.MaxSelections,
            g.Options.Select(o => new ProductOptionSpec(null, o.Name, o.Supplement, o.IsAvailable)).ToList())));

        // Off sale until someone has reviewed the copy.
        duplicate.SetAvailability(false);

        await _productRepository.AddAsync(duplicate, cancellationToken);
        _notifier.MenuChanged(duplicate.RestaurantId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return duplicate.Id;
    }
}
