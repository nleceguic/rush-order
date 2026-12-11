using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Products.Commands;

public record ProductOptionInput(Guid? Id, string Name, decimal Supplement, bool IsAvailable = true);

// Selection is "single" or "multiple".
public record ProductOptionGroupInput(
    Guid? Id,
    string Name,
    string Selection,
    bool Required,
    int? MaxSelections,
    IReadOnlyList<ProductOptionInput> Options);

// Replaces every option group of the product. An empty list removes them all.
public record SetProductOptionGroupsCommand(
    Guid ProductId,
    IReadOnlyList<ProductOptionGroupInput> Groups) : ICommand<Unit>;

public sealed class SetProductOptionGroupsCommandValidator : AbstractValidator<SetProductOptionGroupsCommand>
{
    public const int MaxGroups = 10;
    public const int MaxOptionsPerGroup = 20;

    public SetProductOptionGroupsCommandValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.Groups).NotNull()
            .Must(g => g.Count <= MaxGroups).WithMessage($"A product has at most {MaxGroups} option groups.");

        RuleForEach(x => x.Groups).ChildRules(group =>
        {
            group.RuleFor(g => g.Name).NotEmpty().MaximumLength(ProductOptionGroup.MaxNameLength);
            group.RuleFor(g => g.Selection)
                .Must(s => TryParseSelection(s, out _)).WithMessage("Selection must be 'single' or 'multiple'.");
            group.RuleFor(g => g.MaxSelections)
                .Null().When(g => TryParseSelection(g.Selection, out var s) && s == OptionSelection.Single)
                .WithMessage("A single-choice group has no selection limit.");
            group.RuleFor(g => g.MaxSelections)
                .InclusiveBetween(1, MaxOptionsPerGroup).When(g => g.MaxSelections.HasValue);
            group.RuleFor(g => g.Options).NotEmpty()
                .Must(o => o is null || o.Count <= MaxOptionsPerGroup)
                .WithMessage($"An option group has at most {MaxOptionsPerGroup} options.");
            group.RuleForEach(g => g.Options).ChildRules(option =>
            {
                option.RuleFor(o => o.Name).NotEmpty().MaximumLength(ProductOptionGroup.MaxNameLength);
                option.RuleFor(o => o.Supplement)
                    .GreaterThanOrEqualTo(0)
                    .Must(s => decimal.Round(s, 2) == s).WithMessage("Supplement has at most two decimals.");
            });
        });
    }

    internal static bool TryParseSelection(string? value, out OptionSelection selection) =>
        Enum.TryParse(value, ignoreCase: true, out selection) && Enum.IsDefined(selection);
}

public sealed class SetProductOptionGroupsCommandHandler : IRequestHandler<SetProductOptionGroupsCommand, Unit>
{
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMenuNotifier _notifier;

    public SetProductOptionGroupsCommandHandler(IProductRepository productRepository, IUnitOfWork unitOfWork, IMenuNotifier notifier)
    {
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
    }

    public async Task<Unit> Handle(SetProductOptionGroupsCommand request, CancellationToken cancellationToken)
    {
        var product = await _productRepository.GetByIdAsync(request.ProductId, cancellationToken)
            ?? throw new NotFoundException(nameof(Product), request.ProductId);

        var specs = request.Groups
            .Select(g =>
            {
                SetProductOptionGroupsCommandValidator.TryParseSelection(g.Selection, out var selection);
                return new ProductOptionGroupSpec(
                    g.Id, g.Name, selection, g.Required, g.MaxSelections,
                    g.Options.Select(o => new ProductOptionSpec(o.Id, o.Name, o.Supplement, o.IsAvailable)).ToList());
            })
            .ToList();

        // Rules the validator cannot see on its own, such as a limit above the
        // number of options or an id used twice, come back from the domain.
        try
        {
            product.SetOptionGroups(specs);
        }
        catch (ArgumentException ex)
        {
            throw new BusinessRuleException(ex.Message);
        }

        await _productRepository.UpdateAsync(product, cancellationToken);
        _notifier.MenuChanged(product.RestaurantId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Unit.Value;
    }
}
