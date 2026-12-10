using RushOrder.Domain.ValueObjects;

namespace RushOrder.Domain.Entities;

public sealed class OrderItem
{
    private readonly List<string> _modifiers = [];
    private readonly List<Guid> _optionIds = [];

    public Guid Id { get; private set; }
    public Guid ProductId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public Money UnitPrice { get; private set; } = null!;
    public int Quantity { get; private set; }
    public string? Notes { get; private set; }
    public IReadOnlyList<string> Modifiers => _modifiers.AsReadOnly();
    // The product options behind the modifiers, so the guest can order the same line again.
    public IReadOnlyList<Guid> OptionIds => _optionIds.AsReadOnly();

    public Money LineTotal => UnitPrice * Quantity;

    private OrderItem() { } // EF Core

    internal OrderItem(
        Guid productId,
        string name,
        Money unitPrice,
        int quantity,
        string? notes,
        IEnumerable<string>? modifiers,
        IEnumerable<Guid>? optionIds = null)
    {
        if (productId == Guid.Empty) throw new ArgumentException("ProductId cannot be empty.", nameof(productId));
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(unitPrice);
        if (quantity <= 0) throw new ArgumentException("Quantity must be positive.", nameof(quantity));

        Id = Guid.NewGuid();
        ProductId = productId;
        Name = name.Trim();
        UnitPrice = unitPrice;
        Quantity = quantity;
        Notes = notes?.Trim();
        if (modifiers is not null) _modifiers.AddRange(modifiers.Where(m => !string.IsNullOrWhiteSpace(m)));
        if (optionIds is not null) _optionIds.AddRange(optionIds);
    }

    /// <summary>The same line, with the same id, as a new object.</summary>
    internal OrderItem Copy()
    {
        var copy = new OrderItem(
            ProductId, Name, new Money(UnitPrice.Amount, UnitPrice.Currency), Quantity, Notes, _modifiers, _optionIds);
        copy.Id = Id;
        return copy;
    }

    internal void UpdateQuantity(int quantity)
    {
        if (quantity <= 0) throw new ArgumentException("Quantity must be positive.", nameof(quantity));
        Quantity = quantity;
    }
}
