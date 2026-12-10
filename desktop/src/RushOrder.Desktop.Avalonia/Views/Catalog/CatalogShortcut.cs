#if DEBUG
using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.Input;

namespace RushOrder.Desktop.Avalonia.Views.Catalog;

/// <summary>Ctrl+Shift+K opens the catalog from the main window. Debug builds only: staff
/// never see it.</summary>
internal static class CatalogShortcut
{
    public static readonly KeyGesture Gesture = new(Key.K, KeyModifiers.Control | KeyModifiers.Shift);

    public static void Attach(Window owner)
    {
        CatalogWindow? open = null;
        owner.KeyBindings.Add(new KeyBinding
        {
            Gesture = Gesture,
            Command = new RelayCommand(() =>
            {
                if (open is null)
                {
                    open = new CatalogWindow();
                    open.Closed += (_, _) => open = null;
                    open.Show(owner);
                }
                else
                {
                    open.Activate();
                }
            }),
        });
    }
}
#endif
