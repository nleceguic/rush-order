using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.ViewModels.Home;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Core.Kitchen;
using RushOrder.Desktop.Core.Orders;

namespace RushOrder.Desktop.Avalonia.ViewModels.Kitchen;

/// <summary>How long a ticket has waited, against the kitchen's thresholds.</summary>
public enum WaitLevel { OnTime, Warning, Late }

/// <summary>A dish on a ticket. It is struck through by its line and its quantity: if a guest
/// orders one more of the same, the line is owed again.</summary>
public readonly record struct DishKey(Guid LineId, int Quantity);

public sealed partial class KitchenLineViewModel : ObservableObject
{
    private readonly Action<KitchenLineViewModel> _toggled;

    [ObservableProperty] private bool _isDone;

    public DishKey Key { get; }
    public string Quantity { get; }
    public string Name { get; }
    public string Detail { get; }
    public bool HasDetail => Detail.Length > 0;
    public string AccessibleName => HasDetail ? $"{Quantity} {Name}, {Detail}" : $"{Quantity} {Name}";

    public KitchenLineViewModel(KitchenLineDto line, bool isDone, Action<KitchenLineViewModel> toggled)
    {
        Key = KeyOf(line);
        Quantity = OrderFormat.Quantity(line.Quantity);
        Name = line.Name;
        Detail = OrderFormat.LineDetail(line.Modifiers, line.Notes);
        _isDone = isDone;
        _toggled = toggled;
    }

    public static DishKey KeyOf(KitchenLineDto line) => new(line.Id, line.Quantity);

    [RelayCommand]
    private void Toggle()
    {
        IsDone = !IsDone;
        _toggled(this);
    }
}

/// <summary>An order the kitchen owes, with the dishes this screen's station cooks.</summary>
public sealed partial class KitchenTicketViewModel : ObservableObject
{
    private DateTimeOffset _placedAt;

    [ObservableProperty] private string _timerText = "";
    [ObservableProperty] private WaitLevel _level;
    [ObservableProperty] private bool _allDone;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private string? _note;
    [ObservableProperty] private string? _otherStations;

    /// <summary>The key that selects the ticket, "1" to "9"; null past the ninth.</summary>
    [ObservableProperty] private string? _shortcut;

    public Guid Id { get; }
    public string TableName { get; private set; } = "";
    public string Meta { get; }
    public string OrderNumber { get; }
    public OrderStatus Status { get; private set; }
    public ObservableCollection<KitchenLineViewModel> Lines { get; } = [];

    public string ReadyLabel => AllDone ? "Listo · avisar a sala" : "Listo";

    public KitchenTicketViewModel(KitchenTicketDto ticket)
    {
        Id = ticket.Id;
        OrderNumber = ticket.OrderNumber;
        Meta = $"{(ticket.OrderNumber.Length > 0 ? ShortNumber(ticket.OrderNumber) : "Sin enviar")} · {OrderFormat.Source(ticket.Source)}";
    }

    /// <param name="lines">The dishes of the ticket this station cooks.</param>
    /// <param name="otherStations">The other stations with dishes on it.</param>
    public void Update(
        KitchenTicketDto ticket, IReadOnlyList<KitchenLineDto> lines, IReadOnlyList<string> otherStations,
        StruckDishes done, Action<KitchenLineViewModel> toggled)
    {
        if (TableName != ticket.TableName)
        {
            TableName = ticket.TableName;
            OnPropertyChanged(nameof(TableName));
        }
        Status = ticket.Status;
        _placedAt = ticket.PlacedAt;
        Note = string.IsNullOrWhiteSpace(ticket.Notes) ? null : ticket.Notes;
        OtherStations = otherStations.Count == 0 ? null : $"También en: {string.Join(", ", otherStations)}";

        CollectionSync.Sync(
            Lines, lines, KitchenLineViewModel.KeyOf, row => row.Key,
            line => new KitchenLineViewModel(line, done.Contains(KitchenLineViewModel.KeyOf(line)), toggled),
            (_, _) => { });
        CheckAllDone();
    }

    public void CheckAllDone() => AllDone = Lines.Count > 0 && Lines.All(l => l.IsDone);

    public void Tick(DateTimeOffset now, KitchenSettingsDto settings)
    {
        var waited = now - _placedAt;
        if (waited < TimeSpan.Zero) waited = TimeSpan.Zero;

        TimerText = KitchenFormat.Timer(waited);
        Level = waited.TotalMinutes > settings.LateAfterMinutes ? WaitLevel.Late
            : waited.TotalMinutes >= settings.WarnAfterMinutes ? WaitLevel.Warning
            : WaitLevel.OnTime;
    }

    partial void OnAllDoneChanged(bool value) => OnPropertyChanged(nameof(ReadyLabel));

    // "#2026-0851" is "#0851" for the people in the kitchen.
    private static string ShortNumber(string orderNumber) => $"#{orderNumber[(orderNumber.LastIndexOf('-') + 1)..].TrimStart('#')}";
}

public static class KitchenFormat
{
    /// <summary>"09:15"; from an hour on, "1:09:15".</summary>
    public static string Timer(TimeSpan span) => span.TotalHours >= 1
        ? $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}"
        : $"{span.Minutes:00}:{span.Seconds:00}";
}
