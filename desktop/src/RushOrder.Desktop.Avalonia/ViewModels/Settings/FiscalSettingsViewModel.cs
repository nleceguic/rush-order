using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Core.Restaurants;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Avalonia.ViewModels.Settings;

/// <summary>Who issues the tickets. The owner writes it; the manager only reads it.</summary>
public sealed partial class FiscalSettingsViewModel : WidgetViewModelBase
{
    private readonly RestaurantApiClient _restaurants;
    private readonly SessionState _session;

    [ObservableProperty] private string _legalName = "";
    [ObservableProperty] private string _taxId = "";
    [ObservableProperty] private string _fiscalAddress = "";
    [ObservableProperty] private bool _isMissing;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private string? _error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isSaving;

    public bool CanEdit { get; }

    public FiscalSettingsViewModel(RestaurantApiClient restaurants, SessionState session)
    {
        _restaurants = restaurants;
        _session = session;
        CanEdit = StaffRoles.Parse(session.CurrentUser?.Role) == StaffRole.Owner;
        _ = RefreshAsync();
    }

    protected override async Task LoadAsync()
    {
        if (_session.CurrentRestaurant?.Id is not { } restaurantId) return;
        BeginLoad();
        var result = await _restaurants.GetFiscalDataAsync(restaurantId);
        if (result.Error is { } error)
        {
            ShowFailure(error);
            return;
        }
        Fill(result.Value!);
        ShowReady();
    }

    private void Fill(FiscalDataDto data)
    {
        LegalName = data.LegalName ?? "";
        TaxId = data.TaxId ?? "";
        FiscalAddress = data.FiscalAddress ?? "";
        IsMissing = data.TaxId is null;
        Message = Error = null;
    }

    partial void OnLegalNameChanged(string value) => Message = null;

    partial void OnTaxIdChanged(string value) => Message = null;

    partial void OnFiscalAddressChanged(string value) => Message = null;

    private bool CanSave() => CanEdit && !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task Save()
    {
        if (_session.CurrentRestaurant?.Id is not { } restaurantId) return;
        Message = Error = null;
        if (new[] { LegalName, TaxId, FiscalAddress }.Any(string.IsNullOrWhiteSpace))
        {
            Error = "Rellena los tres datos: sin ellos no se pueden emitir tickets.";
            return;
        }

        IsSaving = true;
        var result = await _restaurants.SaveFiscalDataAsync(restaurantId, LegalName.Trim(), TaxId.Trim(), FiscalAddress.Trim());
        IsSaving = false;
        if (result.Error is { } error)
        {
            Error = error.StatusCode == 400 ? "El NIF no es válido. Revísalo." : OrderFormat.Explain(error);
            return;
        }
        Fill(result.Value!);
        Message = "Datos guardados. Saldrán en los próximos tickets.";
    }
}
