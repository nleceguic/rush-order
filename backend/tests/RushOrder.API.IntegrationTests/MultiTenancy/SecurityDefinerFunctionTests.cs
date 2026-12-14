using Npgsql;
using RushOrder.API.IntegrationTests.Infrastructure;

namespace RushOrder.API.IntegrationTests.MultiTenancy;

/// <summary>
/// The functions that run as their owner, and so read past Row-Level Security, as the migrated
/// database has them: which exist, what they return, which path they search and who may call them.
/// A new one has to be added here on purpose.
/// </summary>
public sealed class SecurityDefinerFunctionTests : IntegrationTestBase
{
    private static readonly string[] TenantResolvers =
    [
        "resolve_tenant_by_customer_id",
        "resolve_tenant_by_provider_payment_id",
        "resolve_tenant_by_restaurant_id",
        "resolve_tenant_by_user_email",
        "resolve_tenant_by_user_id",
    ];

    private static readonly string[] Expected =
        [.. TenantResolvers, "resolve_table_by_qr_code", "resolve_terminal_by_token_hash"];

    public SecurityDefinerFunctionTests(ApiFactory factory) : base(factory) { }

    private sealed record Function(string Name, string Result, string[] Config, bool AppMayExecute, bool PublicMayExecute);

    [Fact]
    public async Task OnlyTheKnownResolvers_RunAsTheirOwner()
    {
        var functions = await SecurityDefinerFunctionsAsync();

        functions.Select(f => f.Name).Should().BeEquivalentTo(Expected);
    }

    [Fact]
    public async Task EachResolver_SearchesPgCatalogFirstAndPgTempLast()
    {
        foreach (var function in await SecurityDefinerFunctionsAsync())
            function.Config.Should().Contain("search_path=pg_catalog, public, pg_temp", function.Name);
    }

    [Fact]
    public async Task TheTenantResolvers_ReturnATenantIdOnly()
    {
        var functions = await SecurityDefinerFunctionsAsync();

        functions.Where(f => TenantResolvers.Contains(f.Name)).Should().OnlyContain(f => f.Result == "uuid");
    }

    [Fact]
    public async Task OnlyTheApplicationRole_MayCallThem()
    {
        foreach (var function in await SecurityDefinerFunctionsAsync())
        {
            function.AppMayExecute.Should().BeTrue(function.Name);
            function.PublicMayExecute.Should().BeFalse(function.Name);
        }
    }

    [Fact]
    public async Task TheApplicationRole_BelongsToNoOtherRole_AndCreatesNothingInTheSchema()
    {
        await using var conn = new NpgsqlConnection(Factory.PostgresConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT
              (SELECT count(*) FROM pg_auth_members m JOIN pg_roles r ON r.oid = m.member WHERE r.rolname = 'rushorder_app'),
              has_schema_privilege('rushorder_app', 'public', 'CREATE')
            """;
        await using var reader = await cmd.ExecuteReaderAsync();
        await reader.ReadAsync();

        (reader.GetInt64(0), reader.GetBoolean(1)).Should().Be((0L, false));
    }

    // Read as the owner: the catalog shows every function, whoever may call it.
    private async Task<List<Function>> SecurityDefinerFunctionsAsync()
    {
        await using var conn = new NpgsqlConnection(Factory.PostgresConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT p.proname,
                   pg_get_function_result(p.oid),
                   coalesce(p.proconfig, '{}'),
                   has_function_privilege('rushorder_app', p.oid, 'EXECUTE'),
                   EXISTS (SELECT 1 FROM aclexplode(coalesce(p.proacl, acldefault('f', p.proowner))) a
                           WHERE a.grantee = 0 AND a.privilege_type = 'EXECUTE')
            FROM pg_proc p
            JOIN pg_namespace n ON n.oid = p.pronamespace
            WHERE n.nspname = 'public' AND p.prosecdef
            """;
        var functions = new List<Function>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            functions.Add(new Function(reader.GetString(0), reader.GetString(1), reader.GetFieldValue<string[]>(2),
                reader.GetBoolean(3), reader.GetBoolean(4)));
        return functions;
    }
}

/// <summary>Who may hold the owner's connection, which Row-Level Security does not apply to.</summary>
public sealed class OwnerConnectionUsersTests
{
    [Fact]
    public void OnlyStartup_TheDemoReset_AndThePlatformAdmin_AskForTheOwnersConnection()
    {
        var assemblies = new[] { typeof(RushOrder.Infrastructure.Persistence.OwnerDatabase).Assembly, typeof(Program).Assembly };

        var users = assemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t.GetConstructors(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Any(c => c.GetParameters().Any(p => p.ParameterType == typeof(RushOrder.Infrastructure.Persistence.OwnerDatabase))))
            .Select(t => t.Name);

        users.Should().BeEquivalentTo(["DatabaseInitializer", "DemoResetService", "AdminRepository"]);
    }
}
