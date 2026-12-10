using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace RushOrder.Desktop.Avalonia.ViewModels.Tables;

/// <summary>"Abrir mesa": how many guests sit down. Starts at the table's capacity.</summary>
public sealed partial class OpenTableDialogViewModel : ObservableObject
{
    public const int MaxGuests = 50;

    private readonly Func<TableItemViewModel, int, Task<string?>> _open;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _title = "";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LessCommand), nameof(MoreCommand))]
    private int _guests;
    [ObservableProperty] private string? _error;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private bool _isBusy;

    private TableItemViewModel? _table;

    /// <param name="open">Opens the table; returns what went wrong, or null.</param>
    public OpenTableDialogViewModel(Func<TableItemViewModel, int, Task<string?>> open) => _open = open;

    public void Show(TableItemViewModel table)
    {
        _table = table;
        Title = $"Abrir {table.Name}";
        Guests = Math.Clamp(table.Capacity, 1, MaxGuests);
        Error = null;
        IsOpen = true;
    }

    [RelayCommand(CanExecute = nameof(CanLess))]
    private void Less() => Guests--;

    private bool CanLess() => Guests > 1;

    [RelayCommand(CanExecute = nameof(CanMore))]
    private void More() => Guests++;

    private bool CanMore() => Guests < MaxGuests;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task Confirm()
    {
        if (_table is null) return;
        IsBusy = true;
        Error = await _open(_table, Guests);
        IsBusy = false;
        if (Error is null) IsOpen = false;
    }

    private bool CanConfirm() => !IsBusy;

    [RelayCommand]
    private void Cancel() => IsOpen = false;
}

public sealed record MoveOption(Guid Id, string Name, string Detail);

/// <summary>"Mover mesa": the free table the guests and their bill move to.</summary>
public sealed partial class MoveTableDialogViewModel : ObservableObject
{
    private readonly Func<TableItemViewModel, Guid, Task<string?>> _move;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _title = "";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private MoveOption? _target;
    [ObservableProperty] private string? _error;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private bool _isBusy;

    private TableItemViewModel? _table;

    public ObservableCollection<MoveOption> Options { get; } = [];

    public bool HasOptions => Options.Count > 0;

    /// <param name="move">Moves the table; returns what went wrong, or null.</param>
    public MoveTableDialogViewModel(Func<TableItemViewModel, Guid, Task<string?>> move) => _move = move;

    public void Show(TableItemViewModel table, IEnumerable<TableItemViewModel> freeTables)
    {
        _table = table;
        Title = $"Mover {table.Name}";
        Options.Clear();
        foreach (var free in freeTables)
            Options.Add(new MoveOption(free.Id, free.Name,
                free.Zone is { Length: > 0 } zone ? $"{zone} · {TableFormat.Pax(free.Capacity)}" : TableFormat.Pax(free.Capacity)));
        OnPropertyChanged(nameof(HasOptions));
        Target = null;
        Error = null;
        IsOpen = true;
    }

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task Confirm()
    {
        if (_table is null || Target is null) return;
        IsBusy = true;
        Error = await _move(_table, Target.Id);
        IsBusy = false;
        if (Error is null) IsOpen = false;
    }

    private bool CanConfirm() => Target is not null && !IsBusy;

    [RelayCommand]
    private void Cancel() => IsOpen = false;
}
