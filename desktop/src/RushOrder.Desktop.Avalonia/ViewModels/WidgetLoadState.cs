namespace RushOrder.Desktop.Avalonia.ViewModels;

/// <summary>What a widget can show. Only <see cref="Ready"/> shows figures, and they always come
/// from the API: on <see cref="Error"/> and <see cref="Offline"/> the widget says what happened
/// and offers a retry.</summary>
public enum WidgetLoadState { Loading, Ready, Empty, Error, Offline }
