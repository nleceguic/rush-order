using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RushOrder.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Makes Row-Level Security effective:
    /// <list type="bullet">
    /// <item><c>rushorder_app</c> becomes a NOLOGIN group role with DML grants only. The login
    /// password is no longer hard-coded here; <see cref="DatabaseInitializer"/> provisions
    /// the login from <c>Database:ConnectionString</c>.</item>
    /// <item><c>tenant_isolation</c> covers all 16 tenant-scoped tables (it covered 7) and
    /// gains WITH CHECK, so rows cannot be written into another tenant either.</item>
    /// </list>
    /// The owner (migration) role keeps bypassing RLS as table owner.
    /// </summary>
    public partial class EnforceRowLevelSecurity : Migration
    {
        private static readonly string[] OriginalTables =
            ["restaurants", "tables", "users", "customers", "orders", "products", "payments"];

        private static readonly string[] AddedTables =
        [
            "categories", "reservations", "product_pairing_rules", "experiments",
            "experiment_results", "order_status_history", "order_ratings",
            "demand_forecasts", "promotions",
        ];

        private const string TenantPredicate =
            @"""TenantId"" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DO $$
BEGIN
  IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'rushorder_app') THEN
    CREATE ROLE rushorder_app NOLOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE;
  ELSE
    ALTER ROLE rushorder_app NOLOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE PASSWORD NULL;
  END IF;
END
$$;

GRANT USAGE ON SCHEMA public TO rushorder_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO rushorder_app;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO rushorder_app;
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO rushorder_app;
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO rushorder_app;
");

            foreach (var table in OriginalTables.Concat(AddedTables))
            {
                migrationBuilder.Sql($@"
ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation ON {table};
CREATE POLICY tenant_isolation ON {table}
    USING ({TenantPredicate})
    WITH CHECK ({TenantPredicate});
");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in AddedTables)
            {
                migrationBuilder.Sql($@"
DROP POLICY IF EXISTS tenant_isolation ON {table};
ALTER TABLE {table} DISABLE ROW LEVEL SECURITY;
");
            }

            foreach (var table in OriginalTables)
            {
                migrationBuilder.Sql($@"
DROP POLICY IF EXISTS tenant_isolation ON {table};
CREATE POLICY tenant_isolation ON {table}
    USING (""TenantId"" = current_setting('app.current_tenant_id', true)::uuid);
");
            }

            migrationBuilder.Sql(@"
ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE SELECT, INSERT, UPDATE, DELETE ON TABLES FROM rushorder_app;
ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE USAGE, SELECT ON SEQUENCES FROM rushorder_app;
");
        }
    }
}
