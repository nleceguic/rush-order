using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RushOrder.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TableBillPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "OrderId",
                table: "payments",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid[]>(
                name: "OrderIds",
                table: "payments",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'::uuid[]");

            migrationBuilder.AddColumn<Guid[]>(
                name: "OrderItemIds",
                table: "payments",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'::uuid[]");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReceiptEmailedAt",
                table: "payments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SplitMode",
                table: "payments",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SplitParts",
                table: "payments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TableId",
                table: "payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tip_currency",
                table: "payments",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "EUR");

            migrationBuilder.AddColumn<decimal>(
                name: "tip_value",
                table: "payments",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PaidAt",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            // Orders closed before payment and kitchen were tracked apart were paid when they closed;
            // earlier payments each covered one order on that order's table.
            migrationBuilder.Sql("""
                UPDATE orders SET "PaidAt" = "UpdatedAt" WHERE "Status" = 'Paid';
                UPDATE payments p
                   SET "OrderIds" = ARRAY[p."OrderId"], "TableId" = o."TableId"
                  FROM orders o
                 WHERE o."Id" = p."OrderId";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_payments_TenantId_TableId",
                table: "payments",
                columns: new[] { "TenantId", "TableId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_payments_TenantId_TableId",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "OrderIds",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "OrderItemIds",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "ReceiptEmailedAt",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "SplitMode",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "SplitParts",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "TableId",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "tip_currency",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "tip_value",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "PaidAt",
                table: "orders");

            migrationBuilder.AlterColumn<Guid>(
                name: "OrderId",
                table: "payments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
