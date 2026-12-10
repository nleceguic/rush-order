using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace RushOrder.Desktop.Avalonia.Views.Catalog;

/// <summary>Pins pseudo-classes such as <c>pointerover</c> or <c>pressed</c> on a control so
/// the catalog can show hover and pressed states side by side, and the capture tests can
/// photograph them without a pointer. Comma-separated, without the leading colon.</summary>
public static class ForcedState
{
    public static readonly AttachedProperty<string?> PseudoClassesProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("PseudoClasses", typeof(ForcedState));

    static ForcedState()
    {
        PseudoClassesProperty.Changed.AddClassHandler<Control>((control, e) =>
        {
            var classes = (IPseudoClasses)control.Classes;
            foreach (var name in Split(e.OldValue as string)) classes.Remove(name);
            Apply(control);
            // Some controls reset their pseudo-classes while they attach (a button clears
            // :pressed), so pin them again once the control has loaded.
            control.Loaded -= OnLoaded;
            control.Loaded += OnLoaded;
        });
    }

    public static string? GetPseudoClasses(Control control) => control.GetValue(PseudoClassesProperty);

    public static void SetPseudoClasses(Control control, string? value) => control.SetValue(PseudoClassesProperty, value);

    private static void OnLoaded(object? sender, RoutedEventArgs e) => Apply((Control)sender!);

    private static void Apply(Control control)
    {
        var classes = (IPseudoClasses)control.Classes;
        foreach (var name in Split(GetPseudoClasses(control))) classes.Add(name);
    }

    private static IEnumerable<string> Split(string? value) =>
        (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => ":" + name);
}
