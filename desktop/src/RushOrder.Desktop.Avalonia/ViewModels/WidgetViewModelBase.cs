using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Avalonia.ViewModels;

public abstract partial class WidgetViewModelBase : ObservableObject
{
    [ObservableProperty]
    private WidgetLoadState _state = WidgetLoadState.Loading;

    /// <summary>What went wrong, in the user's words; null unless <see cref="State"/> is
    /// <see cref="WidgetLoadState.Error"/> or <see cref="WidgetLoadState.Offline"/>.</summary>
    [ObservableProperty]
    private string? _errorMessage;

    private Task? _cycle;
    private bool _again;

    [RelayCommand]
    private Task Retry() => RefreshAsync();

    public Task InitializeAsync() => RefreshAsync();

    /// <summary>Loads again. A call that arrives while a load runs is folded into one more load
    /// after it, so a burst of hub events costs two requests and the last answer always wins.
    /// Called on the UI thread only.</summary>
    public Task RefreshAsync()
    {
        _again = true;
        if (_cycle is not null) return _cycle;

        var cycle = RunAsync();
        // A load that finished synchronously has already cleared the cycle; keep it cleared.
        if (!cycle.IsCompleted) _cycle = cycle;
        return cycle;
    }

    private async Task RunAsync()
    {
        try
        {
            while (_again)
            {
                _again = false;
                await LoadAsync();
            }
        }
        finally
        {
            _cycle = null;
        }
    }

    /// <summary>Fetches from the API and settles <see cref="State"/> with <see cref="ShowReady"/>,
    /// <see cref="ShowEmpty"/> or <see cref="ShowFailure"/>.</summary>
    protected abstract Task LoadAsync();

    /// <summary>Shows the loading state unless the widget already shows data, so a periodic
    /// refresh keeps the figures on screen while it runs instead of blanking to "Cargando…".</summary>
    protected void BeginLoad()
    {
        if (State is not (WidgetLoadState.Ready or WidgetLoadState.Empty)) State = WidgetLoadState.Loading;
    }

    protected void ShowReady() => Settle(WidgetLoadState.Ready, null);

    protected void ShowEmpty() => Settle(WidgetLoadState.Empty, null);

    protected void ShowFailure(ApiError error) => Settle(
        error.Kind == ApiErrorKind.Offline ? WidgetLoadState.Offline : WidgetLoadState.Error,
        WidgetMessages.For(error));

    private void Settle(WidgetLoadState state, string? errorMessage)
    {
        ErrorMessage = errorMessage;
        State = state;
    }
}
