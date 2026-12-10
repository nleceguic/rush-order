using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace RushOrder.Desktop.Avalonia.Controls;

/// <summary>A short notice with an icon, a title and an optional message. The close button
/// appears only when <see cref="CloseCommand"/> is set. The kind is marked by the icon and its
/// colour, and the title always says it in words.</summary>
public sealed class Toast : TemplatedControl
{
    public static readonly StyledProperty<ToastKind> KindProperty =
        AvaloniaProperty.Register<Toast, ToastKind>(nameof(Kind));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<Toast, string?>(nameof(Title));

    public static readonly StyledProperty<string?> MessageProperty =
        AvaloniaProperty.Register<Toast, string?>(nameof(Message));

    public static readonly StyledProperty<ICommand?> CloseCommandProperty =
        AvaloniaProperty.Register<Toast, ICommand?>(nameof(CloseCommand));

    public Toast() => UpdateKind();

    public ToastKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Message
    {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public ICommand? CloseCommand
    {
        get => GetValue(CloseCommandProperty);
        set => SetValue(CloseCommandProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KindProperty) UpdateKind();
    }

    private void UpdateKind()
    {
        PseudoClasses.Set(":info", Kind == ToastKind.Info);
        PseudoClasses.Set(":success", Kind == ToastKind.Success);
        PseudoClasses.Set(":error", Kind == ToastKind.Error);
    }
}
