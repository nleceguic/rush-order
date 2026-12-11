using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Categories.Commands;

public record UpdateCategoryCommand(
    Guid CategoryId,
    string? Name,
    string? Description,
    string? ImageUrl,
    int? SortOrder,
    bool? IsHidden = null) : ICommand<Unit>;

public sealed class UpdateCategoryCommandValidator : AbstractValidator<UpdateCategoryCommand>
{
    public UpdateCategoryCommandValidator()
    {
        RuleFor(x => x.CategoryId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).When(x => x.Name is not null);
        RuleFor(x => x.Description).MaximumLength(1000).When(x => x.Description is not null);
        RuleFor(x => x.SortOrder).GreaterThanOrEqualTo(0).When(x => x.SortOrder.HasValue);
    }
}

public sealed class UpdateCategoryCommandHandler : IRequestHandler<UpdateCategoryCommand, Unit>
{
    private readonly ICategoryRepository _categoryRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMenuNotifier _notifier;

    public UpdateCategoryCommandHandler(ICategoryRepository categoryRepository, IUnitOfWork unitOfWork, IMenuNotifier notifier)
    {
        _categoryRepository = categoryRepository;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
    }

    public async Task<Unit> Handle(UpdateCategoryCommand request, CancellationToken cancellationToken)
    {
        var category = await _categoryRepository.GetByIdAsync(request.CategoryId, cancellationToken)
            ?? throw new NotFoundException(nameof(Category), request.CategoryId);

        category.UpdateDetails(
            request.Name ?? category.Name,
            request.Description ?? category.Description,
            request.ImageUrl ?? category.ImageUrl,
            request.SortOrder ?? category.SortOrder);

        if (request.IsHidden is { } isHidden) category.SetHidden(isHidden);

        await _categoryRepository.UpdateAsync(category, cancellationToken);
        _notifier.MenuChanged(category.RestaurantId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Unit.Value;
    }
}
