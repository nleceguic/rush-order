using Avalonia.Data.Converters;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace RushOrder.Desktop.Avalonia.ViewModels.Home;

/// <summary>What kind of thing needs attention; it decides the colour of the row's dot.</summary>
public enum AttentionKind { TableRequest, Delay, Stock, Anomaly }

/// <summary>One row of "Requiere atención": what happened, how long ago, and the one thing to do about it.</summary>
public sealed partial class AttentionItemViewModel : ObservableObject
{
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _detail = "";
    [ObservableProperty] private string _ageText = "";
    [ObservableProperty] private string _actionLabel = "";
    [ObservableProperty] private string? _actionError;

    public string Key { get; }
    public AttentionKind Kind { get; }
    public IAsyncRelayCommand ActionCommand { get; }

    private Func<Task<bool>> _action = () => Task.FromResult(true);

    public AttentionItemViewModel(string key, AttentionKind kind)
    {
        Key = key;
        Kind = kind;
        ActionCommand = new AsyncRelayCommand(RunAsync);
    }

    public void Update(string title, string detail, string ageText, string actionLabel, Func<Task<bool>> action)
    {
        Title = title;
        Detail = detail;
        AgeText = ageText;
        ActionLabel = actionLabel;
        _action = action;
    }

    private async Task RunAsync()
    {
        ActionError = null;
        if (!await _action()) ActionError = "No se ha podido hacer. Inténtalo de nuevo.";
    }
}

public static class AttentionConverters
{
    public static readonly IValueConverter DotBrush =
        new FuncValueConverter<AttentionKind, IBrush?>(kind => TrendConverters.Resource(kind switch
        {
            AttentionKind.TableRequest => "StateCookingFgBrush",
            AttentionKind.Delay => "StateDangerDotBrush",
            _ => "StateNewFgBrush",
        }));
}
