using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Microsoft.Extensions.Logging.Abstractions;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels.Access;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Auth;
using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Terminals;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Access;

// [AvaloniaFact]: the view model posts connectivity changes and its clock to the UI dispatcher.
public class LoginViewModelTests
{
    private readonly StubApi _api = new();
    private readonly DemoTerminal _demo;
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 6, 19, 42, 0, TimeSpan.Zero));
    private readonly ConnectivityService _connectivity;
    private readonly FakeFlow _flow = new();

    public LoginViewModelTests()
    {
        _demo = new DemoTerminal(_api);
        _connectivity = new ConnectivityService(_time);
    }

    [AvaloniaFact]
    public async Task Shows_the_terminal_staff_with_their_roles_in_Spanish()
    {
        var vm = await LoadedAsync();

        Assert.Equal(StaffListState.Ready, vm.StaffState);
        Assert.Equal(["Carlos", "Sofía", "Miguel", "Lucía"], vm.Staff.Select(s => s.DisplayName));
        Assert.Equal(["Propietario", "Encargado", "Camarero", "Cocina"], vm.Staff.Select(s => s.RoleLabel));
        Assert.Equal(DemoTerminal.Token, _api.Requests.Single().Header(TerminalApiClient.TerminalTokenHeader));
    }

    [AvaloniaFact]
    public async Task The_clock_date_restaurant_and_terminal_are_on_the_left_panel()
    {
        var vm = await LoadedAsync();
        _connectivity.ReportApiReachable(synced: false);

        Assert.Equal("19:42", vm.ClockTime);
        Assert.Equal("Domingo, 6 de diciembre", vm.ClockDate);
        Assert.Equal("El Rincón del Chef", vm.RestaurantName);
        Assert.Equal(ConnectivityIndicator.Online, vm.Connection);
        Assert.Equal("Conectado al servidor · Sala 1", vm.ConnectionLabel);
    }

    [AvaloniaFact]
    public async Task The_pad_is_off_until_someone_is_picked()
    {
        var vm = await LoadedAsync();

        Assert.False(vm.CanType);
        Assert.False(vm.PressDigitCommand.CanExecute("1"));

        vm.SelectedStaff = vm.Staff[0];

        Assert.True(vm.PressDigitCommand.CanExecute("1"));
    }

    [AvaloniaFact]
    public async Task Start_shift_turns_on_with_the_fourth_digit()
    {
        var vm = await LoadedAsync();
        vm.SelectedStaff = vm.Staff[0];

        foreach (var d in "123") vm.PressDigitCommand.Execute(d.ToString());
        Assert.False(vm.StartShiftCommand.CanExecute(null));
        Assert.Equal("Introduce tu PIN", vm.StartLabel);
        Assert.Equal([true, true, true, false], vm.Dots.Select(d => d.IsFilled));

        vm.PressDigitCommand.Execute("4");
        Assert.True(vm.StartShiftCommand.CanExecute(null));
        Assert.Equal("Empezar turno", vm.StartLabel);
        Assert.Equal([true, true, true, true], vm.Dots.Select(d => d.IsFilled));
    }

    [AvaloniaFact]
    public async Task A_PIN_takes_up_to_six_digits_and_backspace_removes_the_last()
    {
        var vm = await LoadedAsync();
        vm.SelectedStaff = vm.Staff[0];

        foreach (var d in "1234567") if (vm.PressDigitCommand.CanExecute(d.ToString())) vm.PressDigitCommand.Execute(d.ToString());
        Assert.Equal("123456", vm.Pin);
        Assert.Equal(6, vm.Dots.Count);

        vm.BackspaceCommand.Execute(null);
        Assert.Equal("12345", vm.Pin);
    }

    [AvaloniaFact]
    public async Task Picking_someone_else_clears_the_PIN()
    {
        var vm = await LoadedAsync();
        vm.SelectedStaff = vm.Staff[0];
        vm.PressDigitCommand.Execute("1");

        vm.SelectedStaff = vm.Staff[1];

        Assert.Equal("", vm.Pin);
    }

    [AvaloniaFact]
    public async Task The_physical_keyboard_types_deletes_and_starts_the_shift()
    {
        var vm = await LoadedAsync();
        vm.SelectedStaff = vm.Staff.Single(s => s.UserId == DemoTerminal.Waiter.Id);

        Assert.True(vm.HandleKey(Key.D1));
        Assert.True(vm.HandleKey(Key.NumPad2));
        Assert.True(vm.HandleKey(Key.D9));
        Assert.True(vm.HandleKey(Key.Back));
        Assert.True(vm.HandleKey(Key.D3));
        Assert.True(vm.HandleKey(Key.NumPad4));
        Assert.Equal("1234", vm.Pin);
        Assert.False(vm.HandleKey(Key.A));

        Assert.True(vm.HandleKey(Key.Enter));
        await Eventually.UntilAsync(() => _flow.Started.Count == 1);
        Assert.Equal(("Miguel", "ML"), (_flow.Started[0].Name, _flow.Started[0].Initials));
    }

    [AvaloniaFact]
    public async Task Enter_without_a_full_PIN_is_left_for_the_focused_button()
    {
        var vm = await LoadedAsync();
        vm.SelectedStaff = vm.Staff[0];

        Assert.False(vm.HandleKey(Key.Enter));
    }

    [AvaloniaFact]
    public async Task The_right_PIN_starts_the_shift_with_the_terminal_token()
    {
        var vm = await LoadedAsync();
        vm.SelectedStaff = vm.Staff.Single(s => s.UserId == DemoTerminal.Owner.Id);
        foreach (var d in DemoTerminal.Pin) vm.PressDigitCommand.Execute(d.ToString());

        await vm.StartShiftCommand.ExecuteAsync(null);

        var started = Assert.Single(_flow.Started);
        Assert.Equal("Owner", started.SignIn.User!.Role);
        Assert.Equal(("Carlos", "CG"), (started.Name, started.Initials));
        Assert.Equal(DemoTerminal.Token, _api.Requests.Last().Header(TerminalApiClient.TerminalTokenHeader));
        Assert.Null(vm.Error);
    }

    [AvaloniaFact]
    public async Task A_wrong_PIN_says_so_and_clears_the_dots()
    {
        var vm = await LoadedAsync();
        vm.SelectedStaff = vm.Staff[0];
        foreach (var d in "9999") vm.PressDigitCommand.Execute(d.ToString());

        await vm.StartShiftCommand.ExecuteAsync(null);

        Assert.Equal("PIN incorrecto. Vuelve a intentarlo.", vm.Error);
        Assert.Equal("", vm.Pin);
        Assert.True(vm.CanType);
        Assert.Empty(_flow.Started);
    }

    [AvaloniaFact]
    public async Task Five_wrong_PINs_lock_that_person_out_for_five_minutes()
    {
        var vm = await LoadedAsync();
        var owner = vm.Staff.Single(s => s.UserId == DemoTerminal.Owner.Id);
        vm.SelectedStaff = owner;

        for (var attempt = 0; attempt < 5; attempt++)
        {
            foreach (var d in "0000") vm.PressDigitCommand.Execute(d.ToString());
            await vm.StartShiftCommand.ExecuteAsync(null);
        }

        Assert.True(vm.IsSelectedLocked);
        Assert.False(vm.CanType);
        Assert.False(vm.PressDigitCommand.CanExecute("1"));
        Assert.Equal("Demasiados intentos fallidos. Podrás volver a intentarlo en 5 min.", vm.Error);

        // Someone else can still sign in on the same terminal.
        vm.SelectedStaff = vm.Staff.Single(s => s.UserId == DemoTerminal.Waiter.Id);
        Assert.True(vm.CanType);
        Assert.Null(vm.Error);

        vm.SelectedStaff = owner;
        Assert.False(vm.CanType);

        _time.Advance(TimeSpan.FromMinutes(3));
        vm.Tick();
        Assert.Equal("Demasiados intentos fallidos. Podrás volver a intentarlo en 2 min.", vm.Error);

        _time.Advance(TimeSpan.FromMinutes(2));
        vm.Tick();
        Assert.True(vm.CanType);
        Assert.Null(vm.Error);
    }

    [AvaloniaFact]
    public async Task A_revoked_terminal_offers_to_pair_again()
    {
        var vm = new LoginViewModel(DemoTerminal.Credential with { Token = "revoked" }, Client(), _connectivity, _time, _flow);
        await vm.StartAsync();

        Assert.Equal(StaffListState.TerminalRevoked, vm.StaffState);

        vm.PairAgainCommand.Execute(null);
        Assert.True(_flow.PairingRequested);
    }

    [AvaloniaFact]
    public async Task Without_a_connection_the_staff_list_loads_when_the_API_is_back()
    {
        _api.Unreachable = true;
        var vm = await LoadedAsync();
        Assert.Equal(StaffListState.Offline, vm.StaffState);

        _api.Unreachable = false;
        _connectivity.ReportApiReachable(synced: false);

        await Eventually.UntilAsync(() => vm.StaffState == StaffListState.Ready);
    }

    [AvaloniaFact]
    public async Task A_server_error_on_the_staff_list_can_be_retried()
    {
        _api.On("api/v1/auth/terminal/staff", _ => StubApi.Status(System.Net.HttpStatusCode.InternalServerError));
        var vm = await LoadedAsync();
        Assert.Equal(StaffListState.Error, vm.StaffState);

        new DemoTerminal(_api);
        await vm.LoadStaffCommand.ExecuteAsync(null);

        Assert.Equal(StaffListState.Ready, vm.StaffState);
    }

    [AvaloniaFact]
    public async Task A_role_the_terminal_does_not_serve_is_refused_with_a_message()
    {
        _demo.People.Add(DemoTerminal.Admin);
        _flow.Refusal = "Tu cuenta no tiene acceso a los terminales del restaurante.";
        var vm = await LoadedAsync();
        vm.SelectedStaff = vm.Staff.Single(s => s.UserId == DemoTerminal.Admin.Id);
        foreach (var d in DemoTerminal.Pin) vm.PressDigitCommand.Execute(d.ToString());

        await vm.StartShiftCommand.ExecuteAsync(null);

        Assert.Equal(_flow.Refusal, vm.Error);
        Assert.Equal("", vm.Pin);
    }

    [AvaloniaFact]
    public async Task The_email_link_opens_the_email_sign_in_with_the_staff_loaded()
    {
        var vm = await LoadedAsync();

        vm.SignInWithEmailCommand.Execute(null);

        Assert.Equal(4, _flow.EmailStaff!.Count);
    }

    private TerminalApiClient Client() => new(_api.CreateClient(), NullLogger<TerminalApiClient>.Instance);

    private async Task<LoginViewModel> LoadedAsync()
    {
        var vm = new LoginViewModel(DemoTerminal.Credential, Client(), _connectivity, _time, _flow);
        await vm.StartAsync();
        return vm;
    }

    private sealed class FakeFlow : IAccessFlow
    {
        public List<(LoginResponse SignIn, string Name, string Initials)> Started { get; } = [];
        public string? Refusal { get; set; }
        public bool PairingRequested { get; private set; }
        public IReadOnlyList<TerminalStaffMemberDto>? EmailStaff { get; private set; }

        public string? StartShift(LoginResponse signIn, string displayName, string initials)
        {
            if (Refusal is not null) return Refusal;
            Started.Add((signIn, displayName, initials));
            return null;
        }

        public void ShowPinLogin(string? notice = null) { }
        public void ShowEmailLogin(IReadOnlyList<TerminalStaffMemberDto> staff) => EmailStaff = staff;
        public void ShowPairing() => PairingRequested = true;
        public void CompletePairing(TerminalCredential credential) { }
    }
}
