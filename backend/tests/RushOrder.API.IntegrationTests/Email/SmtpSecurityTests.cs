using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Common.Options;
using RushOrder.Infrastructure;
using RushOrder.Infrastructure.Services;
using RushOrder.Infrastructure.Settings;

namespace RushOrder.API.IntegrationTests.Email;

public sealed class SmtpSecurityTests
{
    [Theory]
    [InlineData(SmtpSecurity.None, false)]
    [InlineData(SmtpSecurity.Tls, true)]
    [InlineData(SmtpSecurity.StartTls, true)]
    public async Task Send_DeliversAndOnlySignsInEncryptedUnlessToldNotTo(SmtpSecurity security, bool encrypted)
    {
        await using var server = new FakeSmtpServer(security);

        await SendAsync(server, server.Settings(), trustCertificate: true);

        server.Messages.Should().ContainSingle()
            .Which.To.Mailboxes.Should().ContainSingle(to => to.Address == "ana@example.org");
        server.Commands.Where(c => c.Command.StartsWith("AUTH") || c.Command.StartsWith("MAIL"))
            .Should().HaveCount(2).And.OnlyContain(c => c.Encrypted == encrypted);
        server.Commands.Any(c => c.Command == "STARTTLS").Should().Be(security == SmtpSecurity.StartTls);
    }

    [Fact]
    public async Task StartTls_ServerWithoutIt_SendsNothingInTheClear()
    {
        await using var server = new FakeSmtpServer(SmtpSecurity.None);
        var settings = server.Settings();
        settings.Security = SmtpSecurity.StartTls;

        await FluentActions.Awaiting(() => SendAsync(server, settings, trustCertificate: true))
            .Should().ThrowAsync<NotSupportedException>();

        server.Messages.Should().BeEmpty();
        server.Commands.Should().NotContain(c => c.Command.StartsWith("AUTH"));
    }

    [Theory]
    [InlineData(SmtpSecurity.Tls)]
    [InlineData(SmtpSecurity.StartTls)]
    public async Task Send_UntrustedCertificate_IsRefused(SmtpSecurity security)
    {
        await using var server = new FakeSmtpServer(security);

        await FluentActions.Awaiting(() => SendAsync(server, server.Settings(), trustCertificate: false))
            .Should().ThrowAsync<SslHandshakeException>();

        server.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, SmtpSecurity.StartTls)]
    [InlineData("none", SmtpSecurity.None)]
    [InlineData("tls", SmtpSecurity.Tls)]
    [InlineData("starttls", SmtpSecurity.StartTls)]
    public void Setting_AcceptsTheThreeModes(string? value, SmtpSecurity expected)
    {
        using var services = Services(value);

        services.GetRequiredService<IOptions<SmtpSettings>>().Value.Security.Should().Be(expected);
    }

    [Theory]
    [InlineData("ssl")]
    [InlineData("7")]
    public void Setting_AnythingElse_StopsTheStart(string value)
    {
        using var services = Services(value);

        FluentActions.Invoking(() => services.GetRequiredService<IStartupValidator>().Validate())
            .Should().Throw<Exception>().WithMessage("*Smtp:Security*");
    }

    [Fact]
    public void WithoutASupportAddress_TheApiDoesNotStart()
    {
        using var services = Services(null, supportAddress: null);

        FluentActions.Invoking(() => services.GetRequiredService<IStartupValidator>().Validate())
            .Should().Throw<Exception>().WithMessage("*Smtp:SupportAddress*");
    }

    private static Task SendAsync(FakeSmtpServer server, SmtpSettings settings, bool trustCertificate)
    {
        settings.Username = "user";
        settings.Password = "secret";
        var service = new SmtpNotificationService(
            Microsoft.Extensions.Options.Options.Create(settings),
            Microsoft.Extensions.Options.Options.Create(new FrontendOptions { BaseUrl = "https://app.example.org" }),
            Mock.Of<IDemoMode>())
        {
            ServerCertificateValidation = trustCertificate
                ? (_, certificate, _, _) => certificate?.GetCertHashString() == server.Thumbprint
                : null,
        };
        return service.SendPasswordResetAsync("ana@example.org", "token");
    }

    private static ServiceProvider Services(string? security, string? supportAddress = FakeSmtpServer.SupportAddress)
    {
        var keys = Path.Combine(Path.GetTempPath(), "rushorder-tests-unused");
        var settings = new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = "Host=unused",
            ["Redis:ConnectionString"]    = "unused:6379",
            ["Jwt:PrivateKeyPath"]        = Path.Combine(keys, "private.pem"),
            ["Jwt:PublicKeyPath"]         = Path.Combine(keys, "public.pem"),
            ["Frontend:BaseUrl"]          = "https://app.example.org",
            ["Smtp:SupportAddress"]       = supportAddress,
        };
        if (security is not null) settings["Smtp:Security"] = security;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        return new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
    }
}
