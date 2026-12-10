using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Avalonia.ViewModels.Home;

namespace RushOrder.Desktop.Avalonia.Views.Catalog;

public sealed record Rule(string Number, string Text);

public sealed record OrderRow(string Number, string Table, StatusKind State, string Waiter, string Elapsed, string Total);

/// <summary>The visual system on one page, for review and for the capture tests. The rows and
/// texts are specimens that show the controls with realistic lengths; nothing here is data.</summary>
public sealed partial class CatalogView : UserControl
{
    public CatalogView()
    {
        DataContext = this;
        InitializeComponent();
    }

    public IReadOnlyList<Rule> Rules { get; } =
    [
        new("01", "El naranja solo marca acción o selección: botón principal, foco, elemento activo. Nunca un estado."),
        new("02", "Los botones naranjas llevan texto casi negro. El blanco sobre #E37821 no llega al contraste mínimo."),
        new("03", "Cada estado tiene un color y siempre va con su nombre: nadie depende solo del color para leerlo."),
        new("04", "Cifras, horas e importes en JetBrains Mono con números tabulares para que no bailen al actualizarse."),
        new("05", "Cada rol ve solo su menú: encargado, sala o cocina. Cocina trabaja a pantalla completa, sin barra lateral."),
        new("06", "Si un dato no llega, el widget lo dice y ofrece reintentar. Nunca se rellena con datos de ejemplo."),
    ];

    public IReadOnlyList<OrderRow> Orders { get; } =
    [
        new("#0848", "Mesa 3", StatusKind.Served, "Javi Pons", "48 min", "86,20 €"),
        new("#0851", "Mesa 12", StatusKind.Late, "Marta Ruiz", "21 min", "52,50 €"),
        new("#0852", "Mesa 4", StatusKind.New, "Javi Pons", "1 min", "31,00 €"),
        new("#0853", "Terraza 2", StatusKind.Cooking, "Ana Gil", "9 min", "18,40 €"),
        new("#0854", "Barra 1", StatusKind.Ready, "Ana Gil", "12 min", "7,90 €"),
    ];

    /// <summary>The catalog shows the close button; dismissing a toast is the host's job.</summary>
    public ICommand DismissCommand { get; } = new RelayCommand(() => { });

    /// <summary>A day of service for the forecast chart: forecast all day, sales up to 21:00.</summary>
    public IReadOnlyList<ForecastBar> ForecastBars { get; } =
    [
        new(13, 14, 12), new(14, 22, 25), new(15, 12, 10), new(16, 4, 3), new(17, 3, 2),
        new(18, 6, 5), new(19, 12, 14), new(20, 26, 28), new(21, 38, 9), new(22, 24, 0), new(23, 10, 0),
    ];

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
