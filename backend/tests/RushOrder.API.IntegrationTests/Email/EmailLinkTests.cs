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

    [Fact]
    public void WeeklySummary_HasNoBrokenLinks()
    {
        var html = WeeklyInsightsJob.BuildEmailHtml("Casa Ana", "Ana", new WeeklyInsightsDto(
            100m, 80m, 25m, "Paella", 12, "Sopa", "Se pide poco", 21, new DateOnly(2026, 1, 10), 60m, 4, ["Paella"]));

        LinksIn(html).Where(link => !OpensAPage(link)).Should().BeEmpty();
    }

    [Fact]
    public async Task PasswordReset_CarriesTheToken() =>
        LinksIn((await SendAsync(nameof(INotificationService.SendPasswordResetAsync), demo: false))!)
            .Should().OnlyContain(link => link == $"{WebApp}/reset-password?token=a%2Bb%2Fc%3D").And.NotBeEmpty();

    [Fact]
    public async Task Welcome_LeadsToTheStaffPage() =>
        LinksIn((await SendAsync(nameof(INotificationService.SendWelcomeEmailAsync), demo: false))!)
            .Should().Equal($"{WebApp}/staff");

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

    private static async Task<string?> SendAsync(string email, bool demo)
    {
        await using var server = new FakeSmtpServer(SmtpSecurity.None);
        var service = new SmtpNotificationService(
            Microsoft.Extensions.Options.Options.Create(server.Settings()),
            Microsoft.Extensions.Options.Options.Create(new FrontendOptions { BaseUrl = WebApp }),
            Mock.Of<IDemoMode>(d => d.Enabled == demo));

        var method = typeof(INotificationService).GetMethod(email)!;
        await (Task)method.Invoke(service, method.GetParameters().Select(Sample).ToArray())!;

        return server.Messages.SingleOrDefault()?.HtmlBody;
    }

    private static object Sample(ParameterInfo parameter)
    {
        var tenant = Guid.NewGuid();
        if (parameter.ParameterType == typeof(string))
        {
            if (parameter.Name!.Contains("email", StringComparison.OrdinalIgnoreCase)) return "ana@example.org";
            return parameter.Name.Contains("token", StringComparison.OrdinalIgnoreCase) ? "a+b/c=" : "Casa Ana";
        }
        if (parameter.ParameterType == typeof(int)) return 3;
        if (parameter.ParameterType == typeof(byte[])) return new byte[] { 1 };
        if (parameter.ParameterType == typeof(CancellationToken)) return CancellationToken.None;
        if (parameter.ParameterType == typeof(Reservation))
            return Reservation.Create(tenant, Guid.NewGuid(), "Ana", "ana@example.org", "+34 600 000 000", 2,
                DateTimeOffset.UtcNow.AddDays(1), "ABC123");
        if (parameter.ParameterType == typeof(Order))
            return Order.Create(tenant, Guid.NewGuid(), Guid.NewGuid(), 1, default(OrderSource));
        if (parameter.ParameterType == typeof(Product))
            return Product.Create(tenant, Guid.NewGuid(), Guid.NewGuid(), "Paella", new Money(12m, "EUR"));
        if (parameter.ParameterType == typeof(Customer))
        {
            var customer = Customer.Create(tenant, "device");
            customer.OpenAccount("ana@example.org", "Ana Ruiz", "hash");
            return customer;
        }
        throw new NotSupportedException($"Add a sample {parameter.ParameterType.Name} so this email's links are checked.");
    }

    // Links written as text count too: mail clients turn them into real ones.
    [GeneratedRegex("""(?:href="|(?<!href=")(?=https?://))([^"<\s]+)""")]
    private static partial Regex Link();
}
