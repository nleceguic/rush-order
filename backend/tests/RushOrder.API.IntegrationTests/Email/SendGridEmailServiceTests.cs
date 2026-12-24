using Microsoft.Extensions.Logging.Abstractions;
using RushOrder.Infrastructure.Services;
using RushOrder.Infrastructure.Settings;

namespace RushOrder.API.IntegrationTests.Email;

public sealed class SendGridEmailServiceTests
{
    // No sender is written in the code, so without one from the configuration nothing is sent.
    [Fact]
    public async Task WithoutASender_NothingIsSent()
    {
        new SendGridSettings().FromEmail.Should().BeEmpty();
        var service = new SendGridEmailService(
            Microsoft.Extensions.Options.Options.Create(new SendGridSettings { ApiKey = "SG.not-a-key" }),
            NullLogger<SendGridEmailService>.Instance);

        // A real attempt would reach SendGrid and log a failure; this returns before building a client.
        await service.Invoking(s => s.SendHtmlEmailAsync("ana@example.org", "Resumen", "<p>Hola</p>"))
            .Should().CompleteWithinAsync(TimeSpan.FromSeconds(1));
    }
}
