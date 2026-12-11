using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RushOrder.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTicketsAndOrderRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FiscalAddress",
                table: "restaurants",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LegalName",
                table: "restaurants",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxId",
                table: "restaurants",
                type: "character varying(9)",
                maxLength: 9,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TicketIssuedAt",
                table: "payments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TicketRestaurantId",
                table: "payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TicketSequence",
                table: "payments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TicketYear",
                table: "payments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ClientRequestId",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_payments_TicketRestaurantId_TicketYear_TicketSequence",
                table: "payments",
                columns: new[] { "TicketRestaurantId", "TicketYear", "TicketSequence" },
                unique: true,
                filter: "\"TicketSequence\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_orders_TenantId_ClientRequestId",
                table: "orders",
                columns: new[] { "TenantId", "ClientRequestId" },
                unique: true,
                filter: "\"ClientRequestId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_payments_TicketRestaurantId_TicketYear_TicketSequence",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_orders_TenantId_ClientRequestId",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "FiscalAddress",
                table: "restaurants");

            migrationBuilder.DropColumn(
                name: "LegalName",
                table: "restaurants");

            migrationBuilder.DropColumn(
                name: "TaxId",
                table: "restaurants");

            migrationBuilder.DropColumn(
                name: "TicketIssuedAt",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "TicketRestaurantId",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "TicketSequence",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "TicketYear",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "ClientRequestId",
                table: "orders");
        }
    }
}
