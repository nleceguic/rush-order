using RushOrder.Domain.ValueObjects;

namespace RushOrder.Domain.Entities;

public enum OptionSelection
{
    // Pick one: portion size, how the meat is cooked.
    Single,
    // Pick any number up to MaxSelections: extras.
    Multiple
}

// A set of choices a guest makes for one dish. Groups live inside their product
// and are replaced as a whole when staff edit them, so they have no lifecycle of
// their own. Supplements are in the product's currency and never negative: the
// product price is what the cheapest combination costs.
public sealed class ProductOptionGroup
{
    public const int MaxNameLength = 80;

    private readonly List<ProductOption> _options = [];

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public OptionSelection Selection { get; private set; }
    public bool Required { get; private set; }
    public int? MaxSelections { get; private set; }
    public IReadOnlyList<ProductOption> Options => _options.AsReadOnly();

    private ProductOptionGroup() { } // EF Core

    internal ProductOptionGroup(
        Guid id,
        string name,
        OptionSelection selection,
        bool required,
        int? maxSelections,
        IEnumerable<ProductOption> options)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id cannot be empty.", nameof(id));
        Name = ValidName(name, nameof(name));
        _options.AddRange(options);

        if (_options.Count == 0)
            throw new ArgumentException($"Option group '{Name}' needs at least one option.", nameof(options));
        if (_options.Select(o => o.Id).Distinct().Count() != _options.Count)
            throw new ArgumentException($"Option group '{Name}' repeats an option id.", nameof(options));

        if (selection == OptionSelection.Single && maxSelections is not null)
            throw new ArgumentException("A single-choice group has no selection limit.", nameof(maxSelections));
        if (maxSelections is { } max && (max < 1 || max > _options.Count))
            throw new ArgumentException(
                $"MaxSelections must be between 1 and the {_options.Count} options of '{Name}'.", nameof(maxSelections));

        Id = id;
        Selection = selection;
        Required = required;
        MaxSelections = maxSelections;
    }

    internal static string ValidName(string name, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name, paramName);
        var trimmed = name.Trim();
        if (trimmed.Length > MaxNameLength)
            throw new ArgumentException($"Name cannot be longer than {MaxNameLength} characters.", paramName);
        return trimmed;
    }
}

public sealed class ProductOption
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public decimal Supplement { get; private set; }
    public bool IsAvailable { get; private set; } = true;

    private ProductOption() { } // EF Core

    internal ProductOption(Guid id, string name, decimal supplement, bool isAvailable)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id cannot be empty.", nameof(id));
        if (supplement < 0) throw new ArgumentException("Supplement cannot be negative.", nameof(supplement));
        if (decimal.Round(supplement, 2) != supplement)
            throw new ArgumentException("Supplement has at most two decimals.", nameof(supplement));

        Id = id;
        Name = ProductOptionGroup.ValidName(name, nameof(name));
        Supplement = supplement;
        IsAvailable = isAvailable;
    }
}

// What staff send when they edit a product's options. A null id creates a new
// group or option; an existing id keeps it, so carts holding it stay valid.
public sealed record ProductOptionGroupSpec(
    Guid? Id,
    string Name,
    OptionSelection Selection,
    bool Required,
    int? MaxSelections,
    IReadOnlyList<ProductOptionSpec> Options);

public sealed record ProductOptionSpec(Guid? Id, string Name, decimal Supplement, bool IsAvailable = true);

// The price of one unit with the chosen options, how the kitchen reads them and which
// options they were, in menu order.
public sealed record PricedSelection(Money UnitPrice, IReadOnlyList<string> Modifiers, IReadOnlyList<Guid> OptionIds);
