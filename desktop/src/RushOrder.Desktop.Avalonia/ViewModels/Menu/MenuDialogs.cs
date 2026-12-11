using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace RushOrder.Desktop.Avalonia.ViewModels.Menu;

/// <summary>The name of a category, new or existing.</summary>
public sealed partial class CategoryDialogViewModel : ObservableObject
{
    public const int MaxName = 200;

    private readonly Func<Guid?, string, Task<string?>> _save;
    private Guid? _id;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _confirmLabel = "";
    [ObservableProperty] private string? _error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private string _name = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private bool _isBusy;

    /// <param name="save">Saves the name, of a new category when the id is null; returns what went
    /// wrong, or null.</param>
    public CategoryDialogViewModel(Func<Guid?, string, Task<string?>> save) => _save = save;

    public void ShowNew() => Show(null, "Nueva categoría", "Crear categoría", "");

    public void ShowRename(CategoryRowViewModel category) =>
        Show(category.Id, $"Renombrar {category.Name}", "Guardar nombre", category.Name);

    private void Show(Guid? id, string title, string confirm, string name)
    {
        _id = id;
        Title = title;
        ConfirmLabel = confirm;
        Name = name;
        Error = null;
        IsOpen = true;
    }

    private bool CanConfirm => !IsBusy && !string.IsNullOrWhiteSpace(Name);

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task Confirm()
    {
        IsBusy = true;
        Error = await _save(_id, Name.Trim());
        IsBusy = false;
        if (Error is null) IsOpen = false;
    }

    [RelayCommand]
    private void Cancel() => IsOpen = false;
}

/// <summary>Asks before something that cannot be undone.</summary>
public sealed partial class ConfirmDialogViewModel : ObservableObject
{
    private Func<Task<string?>>? _confirm;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _text = "";
    [ObservableProperty] private string _confirmLabel = "";
    [ObservableProperty] private string? _error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private bool _isBusy;

    /// <param name="confirm">What was confirmed; returns what went wrong, or null.</param>
    public void Show(string title, string text, string confirmLabel, Func<Task<string?>> confirm)
    {
        _confirm = confirm;
        Title = title;
        Text = text;
        ConfirmLabel = confirmLabel;
        Error = null;
        IsOpen = true;
    }

    private bool CanConfirm => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task Confirm()
    {
        if (_confirm is null) return;
        IsBusy = true;
        Error = await _confirm();
        IsBusy = false;
        if (Error is null) IsOpen = false;
    }

    [RelayCommand]
    private void Cancel() => IsOpen = false;
}
