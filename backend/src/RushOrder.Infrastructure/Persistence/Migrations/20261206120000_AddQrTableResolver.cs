using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RushOrder.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddQrTableResolver : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // AddRowLevelSecurity granted only on the tables that existed when it ran. Grant on
            // everything created since, and on whatever later migrations create.
            migrationBuilder.Sql(@"
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO rushorder_app;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO rushorder_app;
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO rushorder_app;
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO rushorder_app;
");

            // A guest scanning a QR code has no tenant yet, so the tenant_isolation policy on
            // ""tables"" hides every row from rushorder_app. This function runs as its owner, who is
            // exempt from that policy, and answers one question only: which tenant, restaurant and
            // table an exact QR code belongs to. The caller then binds that tenant and reads
            // everything else under Row-Level Security.
            migrationBuilder.Sql(@"
CREATE FUNCTION resolve_table_by_qr_code(p_qr_code text)
RETURNS TABLE (tenant_id uuid, restaurant_id uuid, table_id uuid)
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = public, pg_temp
AS $$
    SELECT ""TenantId"", ""RestaurantId"", ""Id""
    FROM tables
    WHERE ""QrCode"" = p_qr_code;
$$;

REVOKE ALL ON FUNCTION resolve_table_by_qr_code(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION resolve_table_by_qr_code(text) TO rushorder_app;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP FUNCTION IF EXISTS resolve_table_by_qr_code(text);
ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE SELECT, INSERT, UPDATE, DELETE ON TABLES FROM rushorder_app;
ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE USAGE, SELECT ON SEQUENCES FROM rushorder_app;
");
        }
    }
}
