using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RushOrder.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// AddRowLevelSecurity created rushorder_app able to sign in with a password written in the
    /// repository. No deployment connects as it, so it keeps its grants and policies and loses the
    /// login. An environment that wants the API to run as it grants LOGIN with a password of its own,
    /// as the RLS integration tests do.
    /// </summary>
    public partial class DisableAppRoleLogin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER ROLE rushorder_app NOLOGIN PASSWORD NULL;");
        }

        /// <inheritdoc />
        // The known password does not come back: a role without one cannot sign in with a password.
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER ROLE rushorder_app LOGIN;");
        }
    }
}
