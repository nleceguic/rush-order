using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.Infrastructure;

/// <summary>
/// The API as every test factory runs it, as rushorder_app, with a lower per-table order limit so
/// the tests of that limit stay short.
/// </summary>
public sealed class RlsApiFactory : ApiFactory
{
    public const int TableOrderPermitLimit = 5;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("QrSession:OrderPermitLimit", TableOrderPermitLimit.ToString());
    }
}

[CollectionDefinition("IntegrationRls")]
public sealed class RlsIntegrationTestCollection : ICollectionFixture<RlsApiFactory>;

/// <summary>Base for tests that run against the API with Row-Level Security enforced.</summary>
[Collection("IntegrationRls")]
public abstract class RlsIntegrationTestBase : IAsyncLifetime
{
    protected const string SeededQrCode = "DEMOTABLE001";

    protected readonly RlsApiFactory Factory;

    protected RlsIntegrationTestBase(RlsApiFactory factory) => Factory = factory;

    public Task InitializeAsync() => Factory.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>Reads or writes the database as its owner, outside Row-Level Security.</summary>
    protected async Task<T> AsOwnerAsync<T>(Func<AppDbContext, Task<T>> work)
    {
        using var scope = Factory.Services.CreateScope();
        await using var db = Factory.CreateOwnerDbContext(scope);
        return await work(db);
    }

    protected HttpClient ClientWithToken(string token)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
