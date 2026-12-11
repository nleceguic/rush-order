using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.Updates;
using RushOrder.Desktop.Avalonia.ViewModels.Access;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Updates;

public class UpdateTests
{
    private static async Task<ShellHarness> WithDownloadedUpdateAsync()
    {
        var app = new ShellHarness();
        app.Updater.Available = "1.1.0";
        await app.Updates.FetchAsync(CancellationToken.None);
        return app;
    }

    [AvaloniaFact]
    public async Task A_downloaded_update_waits_for_the_shift_to_end()
    {
        using var app = await WithDownloadedUpdateAsync();

        await app.SignInAsync(DemoTerminal.Waiter);
        Assert.Equal(0, app.Updater.Installs);

        app.Workspace.EndShiftCommand.Execute(null);
        await Eventually.UntilAsync(() => app.Lifetime.IsStopping);
        Assert.Equal(1, app.Updater.Installs);
    }

    [AvaloniaFact]
    public async Task A_shift_closed_for_inactivity_installs_it_too()
    {
        using var app = await WithDownloadedUpdateAsync();
        await app.SignInAsync(DemoTerminal.Waiter);

        app.Shell.EndShift(ShiftEndReason.Idle);

        await Eventually.UntilAsync(() => app.Lifetime.IsStopping);
        Assert.Equal(1, app.Updater.Installs);
    }

    [AvaloniaFact]
    public async Task An_expired_session_does_not_install_it_because_someone_is_still_working()
    {
        using var app = await WithDownloadedUpdateAsync();
        await app.SignInAsync(DemoTerminal.Waiter);

        app.Shell.EndShift(ShiftEndReason.SessionExpired);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.Equal(0, app.Updater.Installs);
        Assert.False(app.Lifetime.IsStopping);
    }

    [AvaloniaFact]
    public async Task The_shift_session_is_revoked_before_the_app_closes()
    {
        using var app = await WithDownloadedUpdateAsync();
        await app.SignInAsync(DemoTerminal.Waiter);

        app.Workspace.EndShiftCommand.Execute(null);
        await Eventually.UntilAsync(() => app.Lifetime.IsStopping);

        Assert.Contains(app.Api.Requests, r => r.Path.EndsWith("auth/logout"));
    }

    [AvaloniaFact]
    public async Task It_waits_for_the_next_shift_to_end_if_someone_signs_in_first()
    {
        using var app = await WithDownloadedUpdateAsync();
        await app.SignInAsync(DemoTerminal.Waiter);
        var revoking = new TaskCompletionSource<HttpResponseMessage>();
        app.Api.OnAsync("api/v1/auth/logout", _ => revoking.Task);

        app.Workspace.EndShiftCommand.Execute(null);
        await app.SignInAsync(DemoTerminal.Manager);
        revoking.SetResult(new HttpResponseMessage(System.Net.HttpStatusCode.NoContent));
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.IsType<WorkspaceViewModel>(app.Shell.Current);
        Assert.Equal(0, app.Updater.Installs);
    }

    [AvaloniaFact]
    public async Task Without_an_update_the_shift_just_ends()
    {
        using var app = new ShellHarness();
        await app.Updates.FetchAsync(CancellationToken.None);
        await app.SignInAsync(DemoTerminal.Waiter);

        app.Workspace.EndShiftCommand.Execute(null);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.IsType<LoginViewModel>(app.Shell.Current);
        Assert.Equal(0, app.Updater.Installs);
        Assert.False(app.Lifetime.IsStopping);
    }

    [AvaloniaFact]
    public async Task Failing_to_look_for_updates_does_not_get_in_the_way()
    {
        using var app = new ShellHarness();
        app.Updater.IsUnreachable = true;

        await app.Updates.FetchAsync(CancellationToken.None);

        Assert.False(app.Updates.IsReady);
    }

    [AvaloniaFact]
    public async Task An_update_that_cannot_be_installed_leaves_the_app_open()
    {
        using var app = await WithDownloadedUpdateAsync();
        app.Updater.CannotInstall = true;

        Assert.False(app.Updates.InstallAndRestart());

        Assert.False(app.Lifetime.IsStopping);
    }

    [AvaloniaFact]
    public void The_app_looks_for_updates_when_it_starts()
    {
        using var app = new ShellHarness();

        Assert.Contains(app.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>(), s => s is UpdateService);
    }
}
