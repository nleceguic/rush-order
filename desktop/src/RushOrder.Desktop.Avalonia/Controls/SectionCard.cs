using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using RushOrder.Desktop.Avalonia.ViewModels;

namespace RushOrder.Desktop.Avalonia.Controls;

/// <summary>A card holding one block of a screen: a title with an optional link, and a body that
/// shows only once its data is ready. Until then it says it is loading, that there is nothing to
/// show, or what failed with a retry; never figures it does not have.</summary>
public sealed class SectionCard : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<SectionCard, string?>(nameof(Title));

    public static readonly StyledProperty<object?> ActionProperty =
        AvaloniaProperty.Register<SectionCard, object?>(nameof(Action));

    public static readonly StyledProperty<WidgetLoadState> StateProperty =
        AvaloniaProperty.Register<SectionCard, WidgetLoadState>(nameof(State));

    public static readonly StyledProperty<string?> ErrorMessageProperty =
        AvaloniaProperty.Register<SectionCard, string?>(nameof(ErrorMessage));

    public static readonly StyledProperty<ICommand?> RetryCommandProperty =
        AvaloniaProperty.Register<SectionCard, ICommand?>(nameof(RetryCommand));

    public static readonly StyledProperty<string> EmptyTextProperty =
        AvaloniaProperty.Register<SectionCard, string>(nameof(EmptyText), WidgetMessages.Empty);

    /// <summary>Whether a line separates the title row from the body, as on cards holding a list.</summary>
    public static readonly StyledProperty<bool> ShowsDividerProperty =
        AvaloniaProperty.Register<SectionCard, bool>(nameof(ShowsDivider), true);

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public object? Action { get => GetValue(ActionProperty); set => SetValue(ActionProperty, value); }
    public WidgetLoadState State { get => GetValue(StateProperty); set => SetValue(StateProperty, value); }
    public string? ErrorMessage { get => GetValue(ErrorMessageProperty); set => SetValue(ErrorMessageProperty, value); }
    public ICommand? RetryCommand { get => GetValue(RetryCommandProperty); set => SetValue(RetryCommandProperty, value); }
    public string EmptyText { get => GetValue(EmptyTextProperty); set => SetValue(EmptyTextProperty, value); }
    public bool ShowsDivider { get => GetValue(ShowsDividerProperty); set => SetValue(ShowsDividerProperty, value); }
}
