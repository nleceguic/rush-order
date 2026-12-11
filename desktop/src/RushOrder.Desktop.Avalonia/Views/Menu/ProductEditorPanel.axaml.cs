using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using RushOrder.Desktop.Avalonia.ViewModels.Menu;

namespace RushOrder.Desktop.Avalonia.Views.Menu;

public partial class ProductEditorPanel : UserControl
{
    public ProductEditorPanel() => AvaloniaXamlLoader.Load(this);

    private async void OnPickPhoto(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ProductEditorViewModel editor || TopLevel.GetTopLevel(this) is not { } window) return;
        var dish = editor.ProductId;
        try
        {
            var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Elegir la foto del plato",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Fotos (JPG, PNG, WebP)") { Patterns = ["*.jpg", "*.jpeg", "*.png", "*.webp"] },
                ],
            });
            if (files.Count == 0) return;

            await using var stream = await files[0].OpenReadAsync();
            var content = await ReadAsync(stream);
            // The window stays usable meanwhile, and someone may have opened another dish.
            if (editor.IsOpen && editor.ProductId == dish) editor.PickPhoto(content);
        }
        catch (Exception)
        {
            editor.ShowPhotoUnreadable();
        }
    }

    // One byte past the limit is enough to know that a file is too large.
    private static async Task<byte[]> ReadAsync(Stream stream)
    {
        var buffer = new byte[MenuFormat.MaxPhotoBytes + 1];
        var read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false);
        return buffer[..read];
    }
}
