using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Core.Kitchen;
using RushOrder.Desktop.Core.Printing;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Avalonia.ViewModels.Settings;

public sealed record PrinterKindChoice(PrinterKind Kind, string Label)
{
    public override string ToString() => Label;
}

public sealed record PaperChoice(int Columns, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One printer of this terminal. What is chosen is kept at once.</summary>
public sealed partial class PrinterEditViewModel : ObservableObject
{
    public static IReadOnlyList<PrinterKindChoice> Kinds { get; } =
    [
        new(PrinterKind.None, "Sin impresora"),
        new(PrinterKind.System, "Instalada en este equipo"),
        new(PrinterKind.Network, "De red (IP)"),
    ];

    public static IReadOnlyList<PaperChoice> Papers { get; } =
        [new(PrinterConfig.WidePaper, "80 mm"), new(PrinterConfig.NarrowPaper, "58 mm")];

    private readonly TicketPrinter _printer;
    private readonly Func<string> _terminalName;
    private readonly Action _changed;

    public Guid? StationId { get; }
    public string Title { get; }
    public ObservableCollection<string> Installed { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSystem), nameof(IsNetwork), nameof(IsChosen))]
    private PrinterKindChoice? _kind;

    [ObservableProperty] private PaperChoice? _paper;
    [ObservableProperty] private string? _name;
    [ObservableProperty] private string _host;
    [ObservableProperty] private decimal? _port;
    [ObservableProperty] private string? _testMessage;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestCommand))]
    private bool _isTesting;

    public bool IsSystem => Kind?.Kind == PrinterKind.System;
    public bool IsNetwork => Kind?.Kind == PrinterKind.Network;
    public bool IsChosen => IsSystem || IsNetwork;

    public PrinterEditViewModel(
        string title, Guid? stationId, PrinterConfig? printer, ObservableCollection<string> installed, TicketPrinter ticketPrinter,
        Func<string> terminalName, Action changed)
    {
        Title = title;
        StationId = stationId;
        Installed = installed;
        _printer = ticketPrinter;
        _terminalName = terminalName;
        _changed = changed;
        printer ??= new PrinterConfig();
        _kind = Kinds.First(k => k.Kind == printer.Kind);
        _paper = Papers.FirstOrDefault(p => p.Columns == printer.Columns) ?? Papers[0];
        _name = printer.Name;
        _host = printer.Host ?? "";
        _port = printer.Port;
    }

    public PrinterConfig ToConfig() => new(
        Kind?.Kind ?? PrinterKind.None, Name, string.IsNullOrWhiteSpace(Host) ? null : Host.Trim(),
        (int)(Port ?? PrinterConfig.RawPort), (Paper ?? Papers[0]).Columns);

    // The combo boxes clear their selection while their items load.
    partial void OnKindChanged(PrinterKindChoice? value)
    {
        if (value is not null) Changed();
    }

    partial void OnPaperChanged(PaperChoice? value)
    {
        if (value is not null) Changed();
    }

    partial void OnNameChanged(string? value)
    {
        if (value is not null) Changed();
    }

    partial void OnHostChanged(string value) => Changed();

    partial void OnPortChanged(decimal? value)
    {
        if (value is not null) Changed();
    }

    private void Changed()
    {
        TestMessage = null;
        TestCommand.NotifyCanExecuteChanged();
        _changed();
    }

    private bool CanTest() => !IsTesting && ToConfig().IsReady();

    [RelayCommand(CanExecute = nameof(CanTest))]
    private async Task Test()
    {
        IsTesting = true;
        TestMessage = "Imprimiendo…";
        var printed = await _printer.PrintTestAsync(ToConfig(), _terminalName());
        TestMessage = printed
            ? "Enviado. Comprueba que ha salido bien."
            : "No responde. Revisa que esté encendida y bien elegida.";
        IsTesting = false;
    }
}

/// <summary>The printers of this terminal: one for tickets, one for whole orders and one per station.</summary>
public sealed partial class PrinterSettingsViewModel : ObservableObject
{
    private readonly TicketPrinter _printer;
    private readonly TerminalPreferencesStore _preferences;
    private readonly ITerminalCredentialStore _store;
    private readonly ObservableCollection<string> _installed = [];

    [ObservableProperty] private string? _error;

    /// <summary>The ticket printer first, then the kitchen's.</summary>
    public ObservableCollection<PrinterEditViewModel> Printers { get; } = [];

    public PrinterSettingsViewModel(TicketPrinter printer, TerminalPreferencesStore preferences, ITerminalCredentialStore store)
    {
        _printer = printer;
        _preferences = preferences;
        _store = store;
        var current = preferences.Current;
        Printers.Add(Edit("Tickets de caja", null, current.TicketPrinter));
        Printers.Add(Edit("Comandas: pedido completo", null, Kitchen(current, null)));
        _ = ListInstalledAsync();
    }

    private static PrinterConfig? Kitchen(TerminalPreferences preferences, Guid? stationId) =>
        preferences.KitchenPrinters?.FirstOrDefault(p => p.StationId == stationId)?.Printer;

    public void ShowStations(IReadOnlyList<KitchenStationDto> stations)
    {
        while (Printers.Count > 2) Printers.RemoveAt(2);
        foreach (var station in stations)
            Printers.Add(Edit($"Comandas: {station.Name}", station.Id, Kitchen(_preferences.Current, station.Id)));
    }

    private async Task ListInstalledAsync()
    {
        foreach (var name in (await _printer.ListPrintersAsync()).Except(_installed).ToList()) _installed.Add(name);
    }

    private PrinterEditViewModel Edit(string title, Guid? stationId, PrinterConfig? config)
    {
        // On the list from the start, unplugged or not: the combo box would drop a choice it does not have.
        if (config?.Name is { } name && !_installed.Contains(name)) _installed.Add(name);
        return new(title, stationId, config, _installed, _printer, () => _store.Load()?.TerminalName ?? "", Save);
    }

    private void Save()
    {
        var saved = _preferences.Save(_preferences.Current with
        {
            TicketPrinter = Printers[0].ToConfig(),
            KitchenPrinters = [.. Printers.Skip(1)
                .Select(p => new KitchenPrinter(p.StationId, p.ToConfig()))
                .Where(p => p.Printer.Kind != PrinterKind.None)],
        });
        Error = saved ? null : TerminalSettingsViewModel.PreferencesNotSaved;
    }
}
