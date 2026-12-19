using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Application.Common.Options;

namespace RushOrder.API.IntegrationTests.Configuration;

public sealed class DevelopmentSettingsTests : IntegrationTestBase
{
    public DevelopmentSettingsTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public void Development_PointsToTheLocalWebAppWithoutAnySetup() =>
        Factory.Services.GetRequiredService<IOptions<FrontendOptions>>().Value.BaseUrl
            .Should().Be("http://localhost:5173");
}
