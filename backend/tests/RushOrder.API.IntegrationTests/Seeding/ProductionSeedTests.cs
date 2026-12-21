using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Persistence;
using RushOrder.Infrastructure.Persistence.Seeders;

namespace RushOrder.API.IntegrationTests.Seeding;

/// <summary>The platform administrator a deployment creates, whose only way in is a reset email.</summary>
public sealed class ProductionSeedTests : RlsIntegrationTestBase
{
    public ProductionSeedTests(RlsApiFactory factory) : base(factory) { }

    [Fact]
    public async Task Seed_MovesTheAdministratorToTheDeploymentsAddress_AndKeepsTheAccount()
    {
        var before = await AdminsAsync();

        await SeedAsync("Admin@Example.org");
        await SeedAsync("admin@example.org");

        var after = await AdminsAsync();
        after.Should().ContainSingle().Which.Should().Be((before.Single().Id, "admin@example.org"));
    }

    [Fact]
    public async Task Seed_AnAddressAnotherAccountUses_StopsTheStart() =>
        await FluentActions.Awaiting(() => SeedAsync(TestConstants.OwnerEmail))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*Seed:AdminEmail*");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("admin")]
    public void Start_WithoutAUsableAdminAddress_FailsNamingTheSetting(string? email) =>
        FluentActions.Invoking(() => DatabaseInitializer.AdminEmail(Configuration(email)))
            .Should().Throw<InvalidOperationException>().WithMessage("Seed:AdminEmail*");

    private Task SeedAsync(string email) =>
        AsOwnerAsync(async db => { await new DatabaseSeeder().SeedProductionDataAsync(db, email); return 0; });

    private Task<List<(Guid Id, string Email)>> AdminsAsync() =>
        AsOwnerAsync(async db => (await db.Users.IgnoreQueryFilters()
                .Where(u => u.Role == UserRole.Admin).ToListAsync())
            .Select(u => (u.Id, u.Email.Value)).ToList());

    private static IConfiguration Configuration(string? email) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Seed:AdminEmail"] = email }).Build();
}
