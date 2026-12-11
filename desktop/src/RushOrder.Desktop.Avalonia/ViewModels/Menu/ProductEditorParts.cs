using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.ViewModels.Home;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Core.Menu;

namespace RushOrder.Desktop.Avalonia.ViewModels.Menu;

public sealed record CategoryChoice(Guid Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>A tag or an allergen with its box.</summary>
/// <param name="value">What is sent to the API when the box is ticked.</param>
public sealed partial class CheckChoice(string value, string label, bool isChecked) : ObservableObject
{
    public string Value { get; } = value;
    public string Label { get; } = label;
    [ObservableProperty] private bool _isChecked = isChecked;

    public static IEnumerable<CheckChoice> ForTags(IReadOnlyList<string> tags) =>
        MenuFormat.Tags.Select(t => new CheckChoice(t.Id, t.Label, tags.Contains(t.Id)));

    /// <summary>The fourteen by law, plus whatever else the dish declares: an allergen must never
    /// vanish because it was written some other way.</summary>
    public static IEnumerable<CheckChoice> ForAllergens(IReadOnlyList<string> declared)
    {
        var left = declared.Where(a => !string.IsNullOrWhiteSpace(a)).ToList();
        foreach (var (name, spellings) in MenuFormat.Allergens)
        {
            var found = left.RemoveAll(a => IsSame(a, name, spellings)) > 0;
            yield return new CheckChoice(name, name, found);
        }
        foreach (var other in left) yield return new CheckChoice(other, other, true);
    }

    private static bool IsSame(string declared, string name, string[] spellings)
    {
        var folded = HomeFormat.Fold(declared.Trim());
        return folded == HomeFormat.Fold(name) || spellings.Contains(folded);
    }
}

/// <summary>One choice of an option group, such as "Ración" or "Extra de queso".</summary>
public sealed partial class OptionEditViewModel : ObservableObject
{
    private readonly Action<OptionEditViewModel> _remove;

    public Guid? Id { get; }
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _supplementText = "0,00";
    [ObservableProperty] private bool _isAvailable = true;

    public decimal? Supplement => OrderFormat.ParseAmount(SupplementText);

    public OptionEditViewModel(ProductOptionDto? option, Action<OptionEditViewModel> remove)
    {
        _remove = remove;
        if (option is null) return;
        Id = option.Id;
        Name = option.Name;
        SupplementText = MenuFormat.Amount(option.Supplement);
        IsAvailable = option.IsAvailable;
    }

    [RelayCommand]
    private void Remove() => _remove(this);
}

/// <summary>A set of choices the guest makes for the dish.</summary>
public sealed partial class OptionGroupEditViewModel : ObservableObject
{
    public const int MaxOptions = 20;

    private readonly Action<OptionGroupEditViewModel> _remove;

    public Guid? Id { get; }
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private bool _isRequired;
    [ObservableProperty] private bool _isMultiple;

    /// <summary>The most a guest can pick; empty for no limit.</summary>
    [ObservableProperty] private string _maxText = "";

    public ObservableCollection<OptionEditViewModel> Options { get; } = [];

    public OptionGroupEditViewModel(ProductOptionGroupDto? group, Action<OptionGroupEditViewModel> remove)
    {
        _remove = remove;
        Options.CollectionChanged += (_, _) => AddOptionCommand.NotifyCanExecuteChanged();
        if (group is null)
        {
            AddOption();
            return;
        }
        Id = group.Id;
        Name = group.Name;
        IsRequired = group.Required;
        IsMultiple = string.Equals(group.Selection, "multiple", StringComparison.OrdinalIgnoreCase);
        MaxText = group.MaxSelections?.ToString() ?? "";
        foreach (var option in group.Options) Options.Add(new OptionEditViewModel(option, RemoveOption));
    }

    private bool CanAddOption => Options.Count < MaxOptions;

    [RelayCommand(CanExecute = nameof(CanAddOption))]
    private void AddOption() => Options.Add(new OptionEditViewModel(null, RemoveOption));

    private void RemoveOption(OptionEditViewModel option) => Options.Remove(option);

    [RelayCommand]
    private void Remove() => _remove(this);

    /// <summary>What the API would refuse, or null.</summary>
    public string? Problem()
    {
        var name = (Name ?? "").Trim();
        if (name.Length == 0) return "Pon un nombre a cada grupo de opciones.";
        if (Options.Count == 0) return $"«{name}» no tiene opciones. Añade una o quita el grupo.";
        if (Options.Any(o => string.IsNullOrWhiteSpace(o.Name))) return $"Pon un nombre a cada opción de «{name}».";
        if (Options.Any(o => o.Supplement is null)) return $"Revisa los suplementos de «{name}»: un importe como 1,50.";
        if (IsMultiple && !string.IsNullOrWhiteSpace(MaxText)
            && (!int.TryParse(MaxText, out var max) || max < 1 || max > Options.Count))
            return $"En «{name}» se pueden elegir entre 1 y {Options.Count}. Déjalo vacío si no hay límite.";
        return null;
    }

    /// <summary>Only once <see cref="Problem"/> finds none.</summary>
    public ProductOptionGroupInput ToInput() => new(
        Id, Name.Trim(), IsMultiple ? "multiple" : "single", IsRequired,
        IsMultiple && int.TryParse(MaxText, out var max) ? max : null,
        [.. Options.Select(o => new ProductOptionInput(o.Id, o.Name.Trim(), o.Supplement ?? 0, o.IsAvailable))]);
}
