using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using RushOrder.API.IntegrationTests.Infrastructure;

namespace RushOrder.API.IntegrationTests.Health;

public sealed class PublicHealthTests : IntegrationTestBase
{
    public PublicHealthTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task Health_FromOutside_ReturnsOnlyTheOverallStatus()
    {
        var context = await GetHealthAsync(IPAddress.Parse("203.0.113.7"));

        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        (await PropertyNamesAsync(context)).Should().Equal("status");
    }

    [Fact]
    public async Task Health_FromInsideTheContainer_ReturnsEveryCheck()
    {
        var context = await GetHealthAsync(IPAddress.Loopback);

        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        (await PropertyNamesAsync(context)).Should().Contain("checks");
    }

    [Theory]
    [InlineData("X-Forwarded-For")]
    [InlineData("X-Original-For")]
    public async Task Health_ThroughAProxyOnTheSameMachine_ReturnsOnlyTheOverallStatus(string header)
    {
        var context = await GetHealthAsync(IPAddress.Loopback, (header, "203.0.113.7"));

        (await PropertyNamesAsync(context)).Should().Equal("status");
    }

    private Task<HttpContext> GetHealthAsync(IPAddress caller, params (string Name, string Value)[] headers) =>
        Factory.Server.SendAsync(context =>
        {
            context.Request.Method = HttpMethods.Get;
            context.Request.Path = "/health";
            context.Connection.RemoteIpAddress = caller;
            foreach (var (name, value) in headers)
                context.Request.Headers[name] = value;
        });

    private static async Task<string[]> PropertyNamesAsync(HttpContext context)
    {
        using var body = await JsonDocument.ParseAsync(context.Response.Body);
        return body.RootElement.EnumerateObject().Select(p => p.Name).ToArray();
    }
}
