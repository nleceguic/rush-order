using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RushOrder.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The API now connects as rushorder_app, so Row-Level Security applies to every request; the
    /// owner only migrates and seeds. The role signs in again, with the password the deployment
    /// configures, which the API sets on every start (OwnerDatabase): no password lives in the
    /// repository. It keeps reading and writing the application's tables and sequences, reaches the
    /// database and the schema, and loses the migration history, which only the owner writes.
    /// </summary>
    public partial class GrantAppRoleLogin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER ROLE rushorder_app LOGIN;
DO $$
BEGIN
  EXECUTE format('GRANT CONNECT ON DATABASE %I TO rushorder_app', current_database());
END
$$;
GRANT USAGE ON SCHEMA public TO rushorder_app;
REVOKE ALL ON TABLE ""__EFMigrationsHistory"" FROM rushorder_app;
");

            // Some requests prove their tenant only through a row Row-Level Security hides until the
            // tenant is known: a staff email at sign-in, the user behind a refresh token, the payment
            // behind a Stripe event, the restaurant a guest signs up or books at, the guest behind a
            // refresh token. Like resolve_table_by_qr_code, each function runs as its owner
            // and answers one question, which tenant; the caller binds it and reads the rest under RLS.
            migrationBuilder.Sql(@"
CREATE FUNCTION resolve_tenant_by_user_email(p_email text)
RETURNS uuid
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, public, pg_temp
AS $$ SELECT ""TenantId"" FROM users WHERE email = p_email; $$;

CREATE FUNCTION resolve_tenant_by_user_id(p_user_id uuid)
RETURNS uuid
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, public, pg_temp
AS $$ SELECT ""TenantId"" FROM users WHERE ""Id"" = p_user_id; $$;

CREATE FUNCTION resolve_tenant_by_provider_payment_id(p_provider_payment_id text)
RETURNS uuid
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, public, pg_temp
AS $$ SELECT ""TenantId"" FROM payments WHERE ""ProviderPaymentId"" = p_provider_payment_id; $$;

CREATE FUNCTION resolve_tenant_by_restaurant_id(p_restaurant_id uuid)
RETURNS uuid
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, public, pg_temp
AS $$ SELECT ""TenantId"" FROM restaurants WHERE ""Id"" = p_restaurant_id; $$;

CREATE FUNCTION resolve_tenant_by_customer_id(p_customer_id uuid)
RETURNS uuid
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, public, pg_temp
AS $$ SELECT ""TenantId"" FROM customers WHERE ""Id"" = p_customer_id; $$;

REVOKE ALL ON FUNCTION resolve_tenant_by_restaurant_id(uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION resolve_tenant_by_customer_id(uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION resolve_tenant_by_restaurant_id(uuid) TO rushorder_app;
GRANT EXECUTE ON FUNCTION resolve_tenant_by_customer_id(uuid) TO rushorder_app;
REVOKE ALL ON FUNCTION resolve_tenant_by_user_email(text) FROM PUBLIC;
REVOKE ALL ON FUNCTION resolve_tenant_by_user_id(uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION resolve_tenant_by_provider_payment_id(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION resolve_tenant_by_user_email(text) TO rushorder_app;
GRANT EXECUTE ON FUNCTION resolve_tenant_by_user_id(uuid) TO rushorder_app;
GRANT EXECUTE ON FUNCTION resolve_tenant_by_provider_payment_id(text) TO rushorder_app;
");

            // Every function that runs as its owner names pg_catalog first and pg_temp last, so nothing
            // a session creates can stand in for what it calls; the two earlier resolvers get the same
            // path. No role creates objects in the schema either (PostgreSQL 15 and later already
            // refuse it to PUBLIC; older servers do not).
            migrationBuilder.Sql(@"
ALTER FUNCTION resolve_table_by_qr_code(text) SET search_path = pg_catalog, public, pg_temp;
ALTER FUNCTION resolve_terminal_by_token_hash(text) SET search_path = pg_catalog, public, pg_temp;
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
REVOKE CREATE ON SCHEMA public FROM rushorder_app;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // CREATE on the schema stays revoked: giving it back would only reopen what Up closed.
            migrationBuilder.Sql(@"
ALTER FUNCTION resolve_table_by_qr_code(text) SET search_path = public, pg_temp;
ALTER FUNCTION resolve_terminal_by_token_hash(text) SET search_path = public, pg_temp;
DROP FUNCTION IF EXISTS resolve_tenant_by_restaurant_id(uuid);
DROP FUNCTION IF EXISTS resolve_tenant_by_customer_id(uuid);
DROP FUNCTION IF EXISTS resolve_tenant_by_user_email(text);
DROP FUNCTION IF EXISTS resolve_tenant_by_user_id(uuid);
DROP FUNCTION IF EXISTS resolve_tenant_by_provider_payment_id(text);
GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE ""__EFMigrationsHistory"" TO rushorder_app;
ALTER ROLE rushorder_app NOLOGIN PASSWORD NULL;
");
        }
    }
}
