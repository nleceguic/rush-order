using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.ViewModels.Home;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Core.Offline;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Avalonia.ViewModels.Shell;

/// <summary>What was done here without the network and clashes with what happened elsewhere, one at
/// a time, for a person to choose. It opens on its own the first time each one appears.</summary>
public sealed partial class ConflictDialogViewModel : ObservableObject, IDisposable
{
    private readonly OfflineQueue _queue;
    private readonly TimeProvider _time;
    private readonly HashSet<Guid> _seen = [];
    private Guid? _shown;
    private bool _disposed;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _mine = "";
    [ObservableProperty] private string _theirs = "";
    [ObservableProperty] private string? _more;
    [ObservableProperty] private bool _canInsist;
    [ObservableProperty] private string _insistLabel = "";
    [ObservableProperty] private string _discardLabel = "";

    public ConflictDialogViewModel(OfflineQueue queue, TimeProvider time)
    {
        _queue = queue;
        _time = time;
        _queue.Changed += OnQueueChanged;
        Update();
    }

    private void OnQueueChanged() => Dispatcher.UIThread.Post(Update);

    private void Update()
    {
        if (_disposed) return;
        var conflicts = _queue.Pending.Where(c => c.Conflict is not null).ToList();
        if (conflicts.Count == 0)
        {
            _shown = null;
            IsOpen = false;
            return;
        }

        // The one being read stays while others arrive.
        var conflict = conflicts.FirstOrDefault(c => c.Id == _shown) ?? conflicts[0];
        _shown = conflict.Id;
        Show(conflict);
        More = conflicts.Count == 1 ? null
            : conflicts.Count == 2 ? "Queda otro cambio por revisar."
            : $"Quedan otros {conflicts.Count - 1} cambios por revisar.";
        if (conflicts.Count(c => _seen.Add(c.Id)) > 0) IsOpen = true;
    }

    private void Show(PendingChange change)
    {
        var conflict = change.Conflict!;
        var at = HomeFormat.Clock(change.At.ToOffset(_time.GetLocalNow().Offset));
        Title = $"{change.Label}: elige qué se queda";
        CanInsist = change.CanInsist();
        (Mine, InsistLabel, DiscardLabel) = change.Kind switch
        {
            PendingKind.PlaceOrder => (
                $"Pedido tomado a las {at}:\n{string.Join('\n', change.Order!.Lines.Select(l => $"{OrderFormat.Quantity(l.Quantity)} {l.Name}"))}",
                conflict.Kind == ConflictKind.DishesGone ? "Enviar el resto" : "Volver a enviar", "Descartar el pedido"),
            PendingKind.OpenTable => ($"Mesa abierta a las {at}.", "Volver a enviar", "Descartar"),
            _ => ($"{OrderFormat.StepLabel(change.To)}, a las {at}.", "Usar la de este terminal", "Dejar la del servidor"),
        };
        Theirs = conflict.Kind switch
        {
            ConflictKind.OrderCancelled => "Cancelado." + (conflict.Reason is { Length: > 0 } why ? $" Motivo: {why}" : ""),
            ConflictKind.OrderPaid => "La cuenta ya está cobrada.",
            ConflictKind.OrderRecalled => $"{OrderFormat.StepLabel(conflict.ServerStatus ?? OrderStatus.Preparing)}: ha vuelto a cocina.",
            ConflictKind.DishesGone => "Ya no se puede pedir:\n" + string.Join('\n', change.Order!.Lines
                .Where(l => conflict.GoneLines!.Contains(l.Id)).Select(l => $"{OrderFormat.Quantity(l.Quantity)} {l.Name}")),
            _ when conflict.StatusCode == 404 => "El servidor ya no lo encuentra.",
            _ => OrderFormat.Explain(new ApiError(ApiErrorKind.Server, "", conflict.StatusCode, Code: conflict.Code)),
        };
    }

    /// <summary>From the sidebar, after having left it for later.</summary>
    [RelayCommand]
    private void Review()
    {
        Update();
        IsOpen = _shown is not null;
    }

    [RelayCommand]
    private void Insist()
    {
        if (_shown is { } id) Decide(() => _queue.Insist(id));
    }

    [RelayCommand]
    private void Discard()
    {
        if (_shown is { } id) Decide(() => _queue.Discard(id));
    }

    // The next one, if there is another, takes its place; a decision that fails again is asked again.
    private void Decide(Action decide)
    {
        _seen.Remove(_shown!.Value);
        _shown = null;
        decide();
        Update();
    }

    [RelayCommand]
    private void Later() => IsOpen = false;

    public void Dispose()
    {
        _disposed = true;
        _queue.Changed -= OnQueueChanged;
    }
}
