using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Core.Results;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels;

public class WidgetViewModelBaseTests
{
    private sealed class FakeWidgetViewModel : WidgetViewModelBase
    {
        public int LoadCount { get; private set; }
        public Func<Task>? OnLoad { get; set; }
        public ApiError? FailWith { get; set; }

        protected override async Task LoadAsync()
        {
            BeginLoad();
            LoadCount++;
            if (OnLoad is not null) await OnLoad();
            if (FailWith is not null) ShowFailure(FailWith); else ShowReady();
        }
    }

    [Fact]
    public void Starts_in_Loading_state_with_no_error()
    {
        var vm = new FakeWidgetViewModel();

        Assert.Equal(WidgetLoadState.Loading, vm.State);
        Assert.Null(vm.ErrorMessage);
    }

    [Fact]
    public async Task RetryCommand_invokes_LoadAsync()
    {
        var vm = new FakeWidgetViewModel();

        await vm.RetryCommand.ExecuteAsync(null);

        Assert.Equal(1, vm.LoadCount);
    }

    [Theory]
    [InlineData(ApiErrorKind.Offline, WidgetLoadState.Offline)]
    [InlineData(ApiErrorKind.Unauthorized, WidgetLoadState.Error)]
    [InlineData(ApiErrorKind.Server, WidgetLoadState.Error)]
    [InlineData(ApiErrorKind.InvalidResponse, WidgetLoadState.Error)]
    public async Task A_failure_maps_to_Offline_or_Error_with_a_message(ApiErrorKind kind, WidgetLoadState expected)
    {
        var vm = new FakeWidgetViewModel { FailWith = new ApiError(kind, "technical detail") };

        await vm.InitializeAsync();

        Assert.Equal(expected, vm.State);
        Assert.False(string.IsNullOrEmpty(vm.ErrorMessage));
        Assert.DoesNotContain("technical detail", vm.ErrorMessage);
    }

    /// <summary>A periodic refresh must not blank a widget that already shows data back to
    /// Loading while its fetch is in flight.</summary>
    [Fact]
    public async Task A_refresh_keeps_Ready_while_the_fetch_is_in_flight()
    {
        var vm = new FakeWidgetViewModel();
        await vm.InitializeAsync();

        var gate = new TaskCompletionSource();
        vm.OnLoad = () => gate.Task;
        var refresh = vm.InitializeAsync();

        Assert.Equal(WidgetLoadState.Ready, vm.State);

        gate.SetResult();
        await refresh;
        Assert.Equal(2, vm.LoadCount);
    }

    [Fact]
    public async Task A_retry_after_a_failure_shows_Loading_while_it_runs()
    {
        var vm = new FakeWidgetViewModel { FailWith = new ApiError(ApiErrorKind.Offline, "down") };
        await vm.InitializeAsync();

        var gate = new TaskCompletionSource();
        vm.OnLoad = () => gate.Task;
        vm.FailWith = null;
        var retry = vm.RetryCommand.ExecuteAsync(null);

        Assert.Equal(WidgetLoadState.Loading, vm.State);

        gate.SetResult();
        await retry;
        Assert.Equal(WidgetLoadState.Ready, vm.State);
        Assert.Null(vm.ErrorMessage);
    }
}
