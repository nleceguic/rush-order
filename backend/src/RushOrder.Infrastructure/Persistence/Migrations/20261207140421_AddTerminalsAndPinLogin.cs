using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RushOrder.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTerminalsAndPinLogin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PinHash",
                table: "users",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "terminals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RestaurantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PairedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    LastUsedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_terminals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_terminals_restaurants_RestaurantId",
                        column: x => x.RestaurantId,
                        principalTable: "restaurants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_terminals_RestaurantId",
                table: "terminals",
                column: "RestaurantId");

            migrationBuilder.CreateIndex(
                name: "IX_terminals_TenantId_RestaurantId",
                table: "terminals",
                columns: new[] { "TenantId", "RestaurantId" });

            migrationBuilder.CreateIndex(
                name: "IX_terminals_TokenHash",
                table: "terminals",
                column: "TokenHash",
                unique: true);

            migrationBuilder.Sql(@"
ALTER TABLE terminals ENABLE ROW LEVEL SECURITY;

CREATE POLICY tenant_isolation ON terminals
    USING (""TenantId"" = current_setting('app.current_tenant_id', true)::uuid);
");

            // A terminal asks for its staff and signs them in before any tenant is known, so the
            // tenant_isolation policy hides every terminal from rushorder_app. This function runs as
            // its owner and answers one question: which tenant, restaurant and terminal an unrevoked
            // token hash belongs to. The caller binds that tenant and reads the rest under RLS.
            migrationBuilder.Sql(@"
CREATE FUNCTION resolve_terminal_by_token_hash(p_token_hash text)
RETURNS TABLE (tenant_id uuid, restaurant_id uuid, terminal_id uuid)
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = public, pg_temp
AS $$
    SELECT ""TenantId"", ""RestaurantId"", ""Id""
    FROM terminals
    WHERE ""TokenHash"" = p_token_hash AND ""RevokedAt"" IS NULL;
$$;

REVOKE ALL ON FUNCTION resolve_terminal_by_token_hash(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION resolve_terminal_by_token_hash(text) TO rushorder_app;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS resolve_terminal_by_token_hash(text);");
            migrationBuilder.Sql("DROP POLICY IF EXISTS tenant_isolation ON terminals;");

            migrationBuilder.DropTable(
                name: "terminals");

            migrationBuilder.DropColumn(
                name: "PinHash",
                table: "users");
        }
    }
}
