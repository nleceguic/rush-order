using System.Net.Http.Json;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.Updates;
using RushOrder.Desktop.Avalonia.ViewModels.Access;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Session;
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

    [AvaloniaFact]
    public async Task A_terminal_left_running_looks_again_until_it_finds_one()
    {
        using var app = new ShellHarness(true, ("Updates:CheckInterval", "00:00:00.020"));
        using var stop = new CancellationTokenSource();
        await app.Updates.StartAsync(stop.Token);

        await Eventually.UntilAsync(() => app.Updater.Fetches >= 3);
        app.Updater.Available = "1.1.0";
        await Eventually.UntilAsync(() => app.Updates.IsReady);
        var fetches = app.Updater.Fetches;
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.Equal(fetches, app.Updater.Fetches);
        await app.Updates.StopAsync(CancellationToken.None);
    }

    [AvaloniaFact]
    public async Task A_quiet_kitchen_installs_it_without_ending_the_shift_and_the_new_version_reopens_it()
    {
        using var app = await WithDownloadedUpdateAsync();
        string? sentRefreshToken = null;
        app.Api.On("api/v1/auth/refresh", request =>
        {
            sentRefreshToken = request.Content!.ReadFromJsonAsync<System.Text.Json.JsonElement>().GetAwaiter().GetResult()
                .GetProperty("refreshToken").GetString();
            return StubApi.Data(new { accessToken = "access-2", refreshToken = "refresh-2", expiresAt = TestServices.Now.AddMinutes(15) });
        });
        await app.SignInAsync(DemoTerminal.Kitchen);

        app.Updates.RequestInstallDuringShift();

        Assert.Equal(1, app.Updater.Installs);
        Assert.True(app.Lifetime.IsStopping);
        Assert.DoesNotContain(app.Api.Requests, r => r.Path.EndsWith("auth/logout"));

        // The new version starts on the same machine.
        app.Shell.Start();
        await Eventually.UntilAsync(() => app.Shell.Current is WorkspaceViewModel);

        Assert.Equal("refresh-token", sentRefreshToken);
        Assert.Equal(DemoTerminal.Kitchen.Id, app.Session.CurrentUser!.Id);
        Assert.Equal("access-2", app.Session.Tokens!.AccessToken);
        Assert.Equal(Routes.Kitchen, app.Workspace.ActiveRoute);
        Assert.Null(app.Services.GetRequiredService<ShiftResumeStore>().Take());
    }

    [AvaloniaFact]
    public async Task A_refused_session_after_the_update_asks_for_the_PIN()
    {
        using var app = new ShellHarness();
        app.Api.On("api/v1/auth/refresh", _ => StubApi.Problem(System.Net.HttpStatusCode.UnprocessableEntity, "Invalid refresh token."));
        app.Services.GetRequiredService<ShiftResumeStore>().Save(Resume(app, savedAgo: TimeSpan.FromSeconds(20)));

        app.Shell.Start();

        await Eventually.UntilAsync(() => app.Shell.Current is LoginViewModel { Notice: "Actualización instalada. Vuelve a entrar." });
        Assert.False(app.Session.IsAuthenticated);
    }

    [AvaloniaFact]
    public void A_shift_saved_by_an_install_that_never_happened_is_not_reopened()
    {
        using var app = new ShellHarness();
        var store = app.Services.GetRequiredService<ShiftResumeStore>();
        store.Save(Resume(app, savedAgo: TimeSpan.FromMinutes(10)));

        app.Shell.Start();

        Assert.IsType<LoginViewModel>(app.Shell.Current);
        Assert.DoesNotContain(app.Api.Requests, r => r.Path.EndsWith("auth/refresh"));
        Assert.Null(store.Take());
    }

    private static ShiftResume Resume(ShellHarness app, TimeSpan savedAgo) => new(
        DemoTerminal.TerminalId,
        new UserInfo(DemoTerminal.Kitchen.Id, DemoTerminal.Kitchen.Email, DemoTerminal.Kitchen.Name, DemoTerminal.Kitchen.Initials, DemoTerminal.Kitchen.Role),
        "refresh-token",
        app.Time.GetUtcNow() - savedAgo);
}
