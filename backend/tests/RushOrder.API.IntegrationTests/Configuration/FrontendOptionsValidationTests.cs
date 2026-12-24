using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Infrastructure;

namespace RushOrder.API.IntegrationTests.Configuration;

public sealed class FrontendOptionsValidationTests : IDisposable
{
    private readonly string _keys = Directory.CreateTempSubdirectory("rushorder-tests-keys").FullName;

    public void Dispose() => Directory.Delete(_keys, recursive: true);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("app.example.org")]
    [InlineData("/menu")]
    [InlineData("ftp://app.example.org")]
    public void Startup_WithoutAUsableWebAppAddress_FailsNamingTheSetting(string? baseUrl)
    {
        using var services = Services(baseUrl);

        var start = () => services.GetRequiredService<IStartupValidator>().Validate();

        start.Should().Throw<OptionsValidationException>().WithMessage("*Frontend:BaseUrl*Frontend__BaseUrl*");
    }

    [Fact]
    public void Startup_WithTheWebAppAddress_Succeeds()
    {
        using var services = Services("https://app.example.org");

        services.GetRequiredService<IStartupValidator>().Validate();
    }

    [Fact]
    public void QrCodes_PointToTheMenuOfTheWebApp()
    {
        using var services = Services("https://app.example.org/");

        services.GetRequiredService<IQrCodeSettings>().BaseUrl.Should().Be("https://app.example.org/menu");
    }

    private ServiceProvider Services(string? baseUrl)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = "Host=unused",
            ["Redis:ConnectionString"]    = "unused:6379",
            ["Jwt:PrivateKeyPath"]        = Path.Combine(_keys, "private.pem"),
            ["Jwt:PublicKeyPath"]         = Path.Combine(_keys, "public.pem"),
            ["Frontend:BaseUrl"]          = baseUrl,
            ["Smtp:SupportAddress"]       = "soporte@example.org",
        }).Build();

        return new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
    }
}
