using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Moq;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Common.Options;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Domain.ValueObjects;
using RushOrder.Infrastructure.Services;
using RushOrder.Infrastructure.Settings;

namespace RushOrder.API.IntegrationTests.Email;

/// <summary>Sends every email the API knows how to write and follows its links to the web app's
/// routes. A new method of <see cref="INotificationService"/> is covered without touching this.</summary>
public sealed partial class EmailLinkTests
{
    private const string WebApp = "https://app.example.org";

    // What someone could type as a name to slip a link of theirs into an email the restaurant sends.
    private const string Markup = "<a href=\"https://attacker.example\">Confirma</a>";

    public static TheoryData<string> Emails =>
        new(typeof(INotificationService).GetMethods().Select(method => method.Name));

    [Theory]
    [MemberData(nameof(Emails))]
    public async Task EveryLink_OpensAPageOfTheWebApp(string email)
    {
        var body = await SendAsync(email, demo: false);

        body.Should().NotBeNull();
        LinksIn(body!).Where(link => !OpensAPage(link)).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Emails))]
    public async Task TextPeopleType_ArrivesAsText(string email)
    {
        var body = await SendAsync(email, demo: false, text: Markup);

        body.Should().NotContain(Markup);
    }

    [Fact]
    public void WeeklySummary_HasNoBrokenLinks_AndShowsNamesAsText()
    {
        string Html(string text) => WeeklyInsightsJob.BuildEmailHtml(text, text, new WeeklyInsightsDto(
            100m, 80m, 25m, text, 12, text, text, 21, new DateOnly(2026, 1, 10), 60m, 4, [text]));

        LinksIn(Html("Casa Ana")).Where(link => !OpensAPage(link)).Should().BeEmpty();
        Html(Markup).Should().NotContain(Markup);
    }

    [Fact]
    public async Task PasswordReset_CarriesTheToken() =>
        LinksIn((await SendAsync(nameof(INotificationService.SendPasswordResetAsync), demo: false))!)
            .Should().OnlyContain(link => link == $"{WebApp}/reset-password?token=a%2Bb%2Fc%3D").And.NotBeEmpty();

    [Fact]
    public async Task Welcome_LeadsToTheStaffPage() =>
        LinksIn((await SendAsync(nameof(INotificationService.SendWelcomeEmailAsync), demo: false))!)
            .Should().Equal($"{WebApp}/staff");

    // An address on a domain the deployment does not own would send customers to whoever owns it.
    [Theory]
    [MemberData(nameof(Emails))]
    public async Task EveryAddressInAnEmail_ComesFromTheConfiguration(string email)
    {
        var body = await SendAsync(email, demo: false);

        Address().Matches(body!).Select(match => match.Value)
            .Where(address => address != FakeSmtpServer.SupportAddress && address != "ana@example.org")
            .Should().BeEmpty();
    }

    [Theory]
    [InlineData(nameof(INotificationService.SendWelcomeEmailAsync))]
    [InlineData(nameof(INotificationService.SendSubscriptionSuspendedAsync))]
    public async Task OwnersAreToldToWriteToTheConfiguredSupportAddress(string email) =>
        (await SendAsync(email, demo: false)).Should().Contain(FakeSmtpServer.SupportAddress);

    [Theory]
    [InlineData(nameof(INotificationService.SendSubscriptionPaymentDueAsync))]
    [InlineData(nameof(INotificationService.SendSubscriptionSuspendedAsync))]
    public async Task SubscriptionEmails_AreNotSentInTheDemo(string email) =>
        (await SendAsync(email, demo: true)).Should().BeNull();

    [Theory]
    [InlineData("/login")]
    [InlineData("/subscriptions")]
    [InlineData("/menu")]
    public void APageThatDoesNotExist_IsABrokenLink(string path) => OpensAPage(WebApp + path).Should().BeFalse();

    private static bool OpensAPage(string link) =>
        link.StartsWith(WebApp + "/", StringComparison.Ordinal) && WebAppRoutes.Contains(new Uri(link).AbsolutePath);

    private static List<string> LinksIn(string html) =>
        Link().Matches(html).Select(match => WebUtility.HtmlDecode(match.Groups[1].Value)).ToList();

    private static async Task<string?> SendAsync(string email, bool demo, string text = "Casa Ana")
    {
        await using var server = new FakeSmtpServer(SmtpSecurity.None);
        var service = new SmtpNotificationService(
            Microsoft.Extensions.Options.Options.Create(server.Settings()),
            Microsoft.Extensions.Options.Options.Create(new FrontendOptions { BaseUrl = WebApp }),
            Mock.Of<IDemoMode>(d => d.Enabled == demo));

        var method = typeof(INotificationService).GetMethod(email)!;
        await (Task)method.Invoke(service, method.GetParameters().Select(parameter => Sample(parameter, text)).ToArray())!;

        return server.Messages.SingleOrDefault()?.HtmlBody;
    }

    /// <param name="text">What a person typed: names, reasons.</param>
    private static object Sample(ParameterInfo parameter, string text)
    {
        var tenant = Guid.NewGuid();
        if (parameter.ParameterType == typeof(string))
        {
            if (parameter.Name!.Contains("email", StringComparison.OrdinalIgnoreCase)) return "ana@example.org";
            return parameter.Name.Contains("token", StringComparison.OrdinalIgnoreCase) ? "a+b/c=" : text;
        }
        if (parameter.ParameterType == typeof(int)) return 3;
        if (parameter.ParameterType == typeof(byte[])) return new byte[] { 1 };
        if (parameter.ParameterType == typeof(CancellationToken)) return CancellationToken.None;
        if (parameter.ParameterType == typeof(Reservation))
            return Reservation.Create(tenant, Guid.NewGuid(), text, "ana@example.org", "+34 600 000 000", 2,
                DateTimeOffset.UtcNow.AddDays(1), "ABC123");
        if (parameter.ParameterType == typeof(Order))
            return Order.Create(tenant, Guid.NewGuid(), Guid.NewGuid(), 1, default(OrderSource));
        if (parameter.ParameterType == typeof(Product))
            return Product.Create(tenant, Guid.NewGuid(), Guid.NewGuid(), text, new Money(12m, "EUR"));
        if (parameter.ParameterType == typeof(Customer))
        {
            var customer = Customer.Create(tenant, "device");
            customer.OpenAccount("ana@example.org", text, "hash");
            return customer;
        }
        throw new NotSupportedException($"Add a sample {parameter.ParameterType.Name} so this email's links are checked.");
    }

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(?:\.[\w-]+)+")]
    private static partial Regex Address();

    // Links written as text count too: mail clients turn them into real ones.
    [GeneratedRegex("""(?:href="|(?<!href=")(?=https?://))([^"<\s]+)""")]
    private static partial Regex Link();
}
