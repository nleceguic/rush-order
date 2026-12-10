using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Menu;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Avalonia.ViewModels.Home;

/// <param name="Kind">Pedido, Mesa or Plato: what opening it leads to.</param>
public sealed record SearchResult(string Kind, string Title, string Detail, string Route, Guid Id);

/// <summary>The header search: an open order by number or table, a table, or a dish. Orders and
/// tables come from what the screen already shows; dishes are read from the menu the first time
/// the search is used, and again each time it opens.</summary>
public sealed partial class HomeSearchViewModel : ObservableObject
{
    public const int MaxResults = 8;

    private readonly ActiveOrdersViewModel _orders;
    private readonly ReservationsViewModel _reservations;
    private readonly MenuApiClient _menu;
    private readonly SessionState _session;
    private readonly INavigationService _nav;
    private IReadOnlyList<ProductSummaryDto> _products = [];

    [ObservableProperty] private string _query = "";
    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _status = "";

    public ObservableCollection<SearchResult> Results { get; } = [];

    public HomeSearchViewModel(
        ActiveOrdersViewModel orders, ReservationsViewModel reservations, MenuApiClient menu,
        SessionState session, INavigationService nav)
    {
        _orders = orders;
        _reservations = reservations;
        _menu = menu;
        _session = session;
        _nav = nav;
    }

    /// <summary>Called when the box gets focus.</summary>
    public async Task LoadDishesAsync()
    {
        var result = await _menu.GetProductsAsync(_session.CurrentRestaurant?.Id, pageSize: 200);
        if (result.IsSuccess) _products = result.Value!;
        Search();
    }

    partial void OnQueryChanged(string value) => Search();

    private void Search()
    {
        Results.Clear();
        var needle = HomeFormat.Fold(Query.Trim().TrimStart('#'));
        IsOpen = needle.Length > 0;
        if (!IsOpen) return;

        bool Matches(string text) => HomeFormat.Fold(text).Contains(needle);

        var found = _orders.Orders
            .Where(o => Matches(o.OrderNumber) || Matches(o.TableName))
            .Select(o => new SearchResult("Pedido", o.OrderNumber, $"{o.TableName} · {HomeFormat.Dishes(o.Items)}", Routes.Orders, o.Id))
            .Concat(_reservations.Tables
                .Where(t => Matches(t.Name) || (t.Zone is { } zone && Matches(zone)))
                .Select(t => new SearchResult("Mesa", t.Name, t.Zone ?? $"{t.Capacity} plazas", Routes.Tables, t.Id)))
            .Concat(_products
                .Where(p => Matches(p.Name))
                .Select(p => new SearchResult("Plato", p.Name,
                    p.IsAvailable ? HomeFormat.Money(p.Price) : "No disponible", Routes.Menu, p.Id)))
            .Take(MaxResults);

        foreach (var result in found) Results.Add(result);
        Status = Results.Count == 0 ? "Nada coincide con la búsqueda" : "";
    }

    [RelayCommand]
    private void Open(SearchResult result)
    {
        Query = "";
        _nav.NavigateTo(result.Route, result.Id);
    }

    /// <summary>Enter opens the first result.</summary>
    [RelayCommand]
    private void OpenFirst()
    {
        if (Results.Count > 0) Open(Results[0]);
    }

    [RelayCommand]
    private void Close() => Query = "";
}
