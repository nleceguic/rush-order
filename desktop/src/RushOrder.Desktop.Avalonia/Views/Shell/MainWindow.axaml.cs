using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;

namespace RushOrder.Desktop.Avalonia.Views.Shell;

public partial class MainWindow : Window
{
    private ShellViewModel? _shell;
    private WindowState _windowedState = WindowState.Normal;

    public MainWindow()
    {
        InitializeComponent();

        // Tunnelling and handled events too, so a press on any control, even one that swallows
        // the event, counts as activity for the inactivity timeout.
        const RoutingStrategies tunnel = RoutingStrategies.Tunnel;
        AddHandler(PointerPressedEvent, (_, _) => _shell?.RegisterActivity(), tunnel, handledEventsToo: true);
        AddHandler(PointerWheelChangedEvent, (_, _) => _shell?.RegisterActivity(), tunnel, handledEventsToo: true);
        AddHandler(KeyDownEvent, (_, _) => _shell?.RegisterActivity(), tunnel, handledEventsToo: true);
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_shell is not null) _shell.PropertyChanged -= OnShellPropertyChanged;
        _shell = DataContext as ShellViewModel;
        if (_shell is not null) _shell.PropertyChanged += OnShellPropertyChanged;
        ApplyFullScreen();
    }

    private void OnShellPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellViewModel.IsFullScreen)) ApplyFullScreen();
    }

    private void ApplyFullScreen()
    {
        var fullScreen = _shell?.IsFullScreen == true;
        if (fullScreen == (WindowState == WindowState.FullScreen)) return;

        if (fullScreen)
        {
            _windowedState = WindowState;
            WindowState = WindowState.FullScreen;
        }
        else
        {
            WindowState = _windowedState;
        }
    }
}
