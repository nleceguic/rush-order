using Avalonia;
using Avalonia.Controls;

namespace RushOrder.Desktop.Avalonia.Controls;

/// <summary>A read-mostly table: a header row over selectable rows. Columns line up through
/// shared size groups, so the header and the row template declare the same
/// <c>SharedSizeGroup</c> names; the template makes the table the sharing scope.</summary>
public sealed class DataTable : ListBox
{
    public static readonly StyledProperty<object?> HeaderProperty =
        AvaloniaProperty.Register<DataTable, object?>(nameof(Header));

    public object? Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }
}
