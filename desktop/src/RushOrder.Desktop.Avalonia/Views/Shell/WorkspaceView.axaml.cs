using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using RushOrder.Desktop.Avalonia.Controls;

namespace RushOrder.Desktop.Avalonia.Views.Shell;

public partial class WorkspaceView : UserControl
{
    private readonly ContentControl _screen;
    private readonly Border _sidebarScrim;
    private IDisposable? _visibilityChanges;

    public WorkspaceView()
    {
        InitializeComponent();
        _screen = this.FindControl<ContentControl>("Screen")!;
        _sidebarScrim = this.FindControl<Border>("SidebarScrim")!;
        _screen.PropertyChanged += (_, e) =>
        {
            if (e.Property == ContentControl.ContentProperty) UpdateSidebarScrim();
        };
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    // Each screen hosts its dialogs beside the sidebar, so their scrim stops at its edge. The
    // sidebar gets its own while any of them shows, so the whole window is covered. A dialog is
    // shown by its own visibility or by a parent's, hence watching every change under the screen.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _visibilityChanges = IsVisibleProperty.Changed.AddClassHandler<Visual>((visual, _) =>
        {
            if (_screen.IsVisualAncestorOf(visual)) UpdateSidebarScrim();
        });
        UpdateSidebarScrim();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _visibilityChanges?.Dispose();
        _visibilityChanges = null;
        base.OnDetachedFromVisualTree(e);
    }

    // The logical tree, because a dialog that has just been shown has not been templated yet,
    // so it is not in the visual tree and its IsEffectivelyVisible is not up to date.
    private void UpdateSidebarScrim() =>
        _sidebarScrim.IsVisible = _screen.GetLogicalDescendants().OfType<ModalDialog>().Any(Shows);

    private bool Shows(ILogical dialog)
    {
        for (var node = dialog; node is not null && node != _screen; node = node.LogicalParent)
            if (node is Visual { IsVisible: false }) return false;
        return true;
    }
}
