using Avalonia;
using Avalonia.Controls;

namespace RushOrder.Desktop.Avalonia.Controls;

/// <summary>A modal dialog: a scrim over the whole host and a centred card with a title, the
/// content and a row of actions. Place it in an overlay that covers the window; the scrim takes
/// the pointer so nothing behind it can be clicked.</summary>
public sealed class ModalDialog : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<ModalDialog, string?>(nameof(Title));

    public static readonly StyledProperty<object?> ActionsProperty =
        AvaloniaProperty.Register<ModalDialog, object?>(nameof(Actions));

    public static readonly StyledProperty<double> CardMaxWidthProperty =
        AvaloniaProperty.Register<ModalDialog, double>(nameof(CardMaxWidth), 480);

    /// <summary>How wide the card may grow; dialogs with two columns need more than the default.</summary>
    public double CardMaxWidth
    {
        get => GetValue(CardMaxWidthProperty);
        set => SetValue(CardMaxWidthProperty, value);
    }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public object? Actions
    {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }
}
