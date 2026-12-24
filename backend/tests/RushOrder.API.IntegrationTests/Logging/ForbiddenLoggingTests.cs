using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using Serilog.Events;

namespace RushOrder.API.IntegrationTests.Logging;

/// <summary>
/// Every 403 leaves one Warning line with the status, path, correlation id, tenant and user, as the
/// security checklist asks; production keeps nothing below Warning.
/// </summary>
public sealed class ForbiddenLoggingTests : IntegrationTestBase
{
    public ForbiddenLoggingTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task ARoleCheckThatRefuses_IsLoggedWithTheTenantAndTheUser()
    {
        var (waiter, token, _) = await Auth.LoginAsync(TestConstants.WaiterEmail, TestConstants.DemoPassword);

        var response = await waiter.PostAsJsonAsync("/api/v1/terminals", new { restaurantId = Guid.NewGuid(), name = "Barra" });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        ShouldHaveOneWarningFor("/api/v1/terminals", token);
    }

    [Fact]
    public async Task AHandlerThatRefuses_IsLoggedWithTheTenantAndTheUser()
    {
        var (manager, token, _) = await Auth.LoginAsync(TestConstants.ManagerEmail, TestConstants.DemoPassword);
        var ownerId = await InDatabaseAsync(db =>
            db.Users.IgnoreQueryFilters().Where(u => u.Email.Value == TestConstants.OwnerEmail).Select(u => u.Id).SingleAsync());
        var path = $"/api/v1/auth/users/{ownerId}/pin";

        var response = await manager.PutAsJsonAsync(path, new { pin = "0000" });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var line = ShouldHaveOneWarningFor(path, token);
        line.Properties["Reason"].ToString().Should().Contain("owner");
    }

    private LogEvent ShouldHaveOneWarningFor(string path, string accessToken)
    {
        var claims = new JwtSecurityTokenHandler().ReadJwtToken(accessToken).Claims.ToList();
        var userId = claims.Single(c => c.Type == "sub").Value;
        // The sink outlives each test; every test seeds its users with new ids.
        var forPath = Factory.Logs.Events
            .Where(e => e.Level >= LogEventLevel.Warning && e.RenderMessage().Contains(path) && e.RenderMessage().Contains(userId))
            .ToList();

        var line = forPath.Should().ContainSingle().Subject;
        line.Level.Should().Be(LogEventLevel.Warning);
        var text = line.RenderMessage();
        text.Should().Contain("403")
            .And.Contain($"TenantId=\"{claims.Single(c => c.Type == "tid").Value}\"")
            .And.Contain($"UserId=\"{userId}\"")
            .And.MatchRegex("CorrelationId=\"[^\"-][^\"]*\"")
            .And.NotContain(accessToken);
        return line;
    }

    private async Task<T> InDatabaseAsync<T>(Func<RushOrder.Infrastructure.Persistence.AppDbContext, Task<T>> query)
    {
        using var scope = Factory.Services.CreateScope();
        return await query(Factory.CreateOwnerDbContext(scope));
    }
}
