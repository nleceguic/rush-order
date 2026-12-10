using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace RushOrder.Desktop.Avalonia.Controls;

/// <summary>A state pill: coloured dot plus label, never colour alone. The label defaults to the
/// Spanish name of <see cref="Kind"/>; <see cref="Text"/> replaces it when a screen needs a
/// more specific wording ("Retraso · 12 min").</summary>
public sealed class StatusBadge : TemplatedControl
{
    public static readonly StyledProperty<StatusKind> KindProperty =
        AvaloniaProperty.Register<StatusBadge, StatusKind>(nameof(Kind));

    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<StatusBadge, string?>(nameof(Text));

    public static readonly DirectProperty<StatusBadge, string> LabelProperty =
        AvaloniaProperty.RegisterDirect<StatusBadge, string>(nameof(Label), b => b.Label);

    private string _label = LabelFor(StatusKind.New);

    public StatusBadge() => UpdateState();

    public StatusKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>What the badge shows: <see cref="Text"/> when set, else the state's name.</summary>
    public string Label
    {
        get => _label;
        private set => SetAndRaise(LabelProperty, ref _label, value);
    }

    public static string LabelFor(StatusKind kind) => kind switch
    {
        StatusKind.New => "Nuevo",
        StatusKind.Cooking => "En cocina",
        StatusKind.Ready => "Listo",
        StatusKind.Served => "Servido",
        StatusKind.Late => "Retraso",
        StatusKind.Free => "Libre",
        StatusKind.Occupied => "Ocupada",
        StatusKind.BillRequested => "Pide la cuenta",
        StatusKind.Booked => "Reservada",
        StatusKind.Cleaning => "Limpieza",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KindProperty || change.Property == TextProperty) UpdateState();
    }

    private void UpdateState()
    {
        foreach (var kind in Enum.GetValues<StatusKind>())
        {
            PseudoClasses.Set(PseudoClassFor(kind), kind == Kind);
        }
        Label = string.IsNullOrWhiteSpace(Text) ? LabelFor(Kind) : Text;
    }

    // :new, :cooking, :bill-requested … for the theme's selectors.
    private static string PseudoClassFor(StatusKind kind) => kind switch
    {
        StatusKind.BillRequested => ":bill-requested",
        _ => ":" + kind.ToString().ToLowerInvariant(),
    };
}
