using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Core.Menu;

namespace RushOrder.Desktop.Avalonia.ViewModels.Orders;

public sealed partial class OptionViewModel : ObservableObject
{
    private readonly Action<OptionViewModel> _chosen;

    public ProductOptionDto Option { get; }
    public string Name => Option.Name;
    public string Detail => !Option.IsAvailable ? "Agotado"
        : Option.Supplement > 0 ? "+" + OrderFormat.Money(Option.Supplement)
        : "";

    [ObservableProperty] private bool _isChosen;
    [ObservableProperty] private bool _canChoose;

    public OptionViewModel(ProductOptionDto option, Action<OptionViewModel> chosen)
    {
        Option = option;
        _chosen = chosen;
        CanChoose = option.IsAvailable;
    }

    partial void OnIsChosenChanged(bool value) => _chosen(this);
}

public sealed class OptionGroupViewModel
{
    private readonly ProductOptionGroupDto _group;
    private readonly int _limit;
    private readonly Action _changed;

    public string Name => _group.Name;
    public string Hint { get; }
    public IReadOnlyList<OptionViewModel> Options { get; }
    public IReadOnlyList<ProductOptionDto> Chosen => [.. Options.Where(o => o.IsChosen).Select(o => o.Option)];
    public bool IsComplete => !_group.Required || Options.Any(o => o.IsChosen);

    public OptionGroupViewModel(ProductOptionGroupDto group, Action changed)
    {
        _group = group;
        _changed = changed;
        _limit = group.Selection == "single" ? 1 : group.MaxSelections ?? group.Options.Count;
        var limit = _limit == 1 ? "Elige una" : _limit < group.Options.Count ? $"Hasta {_limit}" : "Las que quieras";
        Hint = group.Required ? $"{limit} · obligatorio" : limit;
        Options = [.. group.Options.Select(o => new OptionViewModel(o, OnChosen))];
    }

    private void OnChosen(OptionViewModel option)
    {
        // Picking another one of a single choice replaces the first.
        if (option.IsChosen && _limit == 1)
            foreach (var other in Options.Where(o => o != option)) other.IsChosen = false;

        var full = _limit > 1 && Options.Count(o => o.IsChosen) >= _limit;
        foreach (var o in Options) o.CanChoose = o.Option.IsAvailable && (o.IsChosen || !full);
        _changed();
    }
}

/// <summary>The options of a dish, under the same rules the API enforces.</summary>
public sealed partial class OptionPickerViewModel : ObservableObject
{
    private readonly ProductDetailDto _product;
    private readonly Action<IReadOnlyList<ProductOptionDto>> _pick;
    private readonly Action _cancel;

    [ObservableProperty] private string _confirmLabel = "";

    public string Title => _product.Name;
    public IReadOnlyList<OptionGroupViewModel> Groups { get; }

    public OptionPickerViewModel(ProductDetailDto product, Action<IReadOnlyList<ProductOptionDto>> pick, Action cancel)
    {
        _product = product;
        _pick = pick;
        _cancel = cancel;
        Groups = [.. product.OptionGroups.Select(g => new OptionGroupViewModel(g, OnChanged))];
        OnChanged();
    }

    private IReadOnlyList<ProductOptionDto> Chosen => [.. Groups.SelectMany(g => g.Chosen)];

    private void OnChanged()
    {
        ConfirmLabel = $"Añadir · {OrderFormat.Money(_product.Price + Chosen.Sum(o => o.Supplement))}";
        ConfirmCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private void Confirm() => _pick(Chosen);

    private bool CanConfirm() => Groups.All(g => g.IsComplete);

    [RelayCommand]
    private void Cancel() => _cancel();
}
