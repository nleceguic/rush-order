using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RushOrder.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderPushSubscriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "order_push_subscriptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Endpoint = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    P256dh = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Auth = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Language = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_push_subscriptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_order_push_subscriptions_orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_order_push_subscriptions_OrderId_Endpoint",
                table: "order_push_subscriptions",
                columns: new[] { "OrderId", "Endpoint" },
                unique: true);

            // Guests write these rows with a table session token: isolate tenants in the database
            // too. rushorder_app gets privileges on new tables through AddQrTableResolver.
            migrationBuilder.Sql(@"
ALTER TABLE order_push_subscriptions ENABLE ROW LEVEL SECURITY;

CREATE POLICY tenant_isolation ON order_push_subscriptions
    USING (""TenantId"" = current_setting('app.current_tenant_id', true)::uuid);
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP POLICY IF EXISTS tenant_isolation ON order_push_subscriptions;");

            migrationBuilder.DropTable(
                name: "order_push_subscriptions");
        }
    }
}
