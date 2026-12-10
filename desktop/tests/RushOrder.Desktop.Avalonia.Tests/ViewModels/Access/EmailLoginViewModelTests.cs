using Avalonia.Headless.XUnit;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels.Access;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Access;

public class EmailLoginViewModelTests
{
    [AvaloniaFact]
    public async Task Email_sign_in_starts_the_same_shift_greeting_the_person_by_name()
    {
        using var app = new ShellHarness();
        await Eventually.UntilAsync(() => app.Login.StaffState == StaffListState.Ready);
        app.Api.OnData("api/v1/auth/login", DemoTerminal.Tokens(DemoTerminal.Waiter));

        app.Login.SignInWithEmailCommand.Execute(null);
        var email = Assert.IsType<EmailLoginViewModel>(app.Shell.Current);
        email.Credentials.Email = DemoTerminal.Waiter.Email;
        email.Credentials.Password = "Demo1234!";
        await email.Credentials.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(Routes.Tables, app.Workspace.ActiveRoute);
        Assert.Equal(("Miguel", "ML"), (app.Workspace.UserName, app.Workspace.UserInitials));
    }

    [AvaloniaFact]
    public async Task An_account_of_another_restaurant_is_refused()
    {
        using var app = new ShellHarness();
        app.Api.OnData("api/v1/auth/login", DemoTerminal.Tokens(DemoTerminal.Waiter) with
        {
            User = new { id = Guid.NewGuid(), email = "ana@otro.es", role = "Waiter", restaurants = new[] { Guid.NewGuid() } },
        });

        app.Login.SignInWithEmailCommand.Execute(null);
        var email = Assert.IsType<EmailLoginViewModel>(app.Shell.Current);
        email.Credentials.Email = "ana@otro.es";
        email.Credentials.Password = "x";
        await email.Credentials.SubmitCommand.ExecuteAsync(null);

        Assert.Equal("Esta cuenta no trabaja en El Rincón del Chef.", email.Credentials.Error);
        Assert.False(app.Session.IsAuthenticated);
    }

    [AvaloniaFact]
    public void Back_returns_to_the_PIN_screen()
    {
        using var app = new ShellHarness();
        app.Login.SignInWithEmailCommand.Execute(null);

        Assert.IsType<EmailLoginViewModel>(app.Shell.Current).BackCommand.Execute(null);

        Assert.IsType<LoginViewModel>(app.Shell.Current);
    }

    [Theory]
    [InlineData("owner@demo.com", "OW")]
    [InlineData("j.p@demo.com", "JP")]
    [InlineData("1234@demo.com", "?")]
    public void Initials_from_an_email_when_the_staff_list_has_no_name(string email, string initials) =>
        Assert.Equal(initials, EmailLoginViewModel.InitialsOf(email));
}
