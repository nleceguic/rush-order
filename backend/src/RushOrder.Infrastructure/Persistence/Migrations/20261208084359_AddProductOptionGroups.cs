using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RushOrder.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProductOptionGroups : Migration
    {
        // Order items have always had modifiers in the domain but they were never stored,
        // so saved items lack the key and would load with a null list.
        public const string BackfillOrderItemModifiersSql = """
            UPDATE orders
            SET items = (
                SELECT jsonb_agg(
                    CASE WHEN item ? 'Modifiers' THEN item ELSE item || jsonb_build_object('Modifiers', '[]'::jsonb) END
                    ORDER BY position)
                FROM jsonb_array_elements(items) WITH ORDINALITY AS t(item, position))
            WHERE jsonb_typeof(items) = 'array' AND jsonb_array_length(items) > 0;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "option_groups",
                table: "products",
                type: "jsonb",
                nullable: true);

            // EF writes [] for a product without options; give existing rows the same
            // value so queries over the column never have to special-case NULL.
            migrationBuilder.Sql("UPDATE products SET option_groups = '[]'::jsonb WHERE option_groups IS NULL;");

            migrationBuilder.Sql(BackfillOrderItemModifiersSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "option_groups",
                table: "products");
        }
    }
}
