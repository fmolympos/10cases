using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TenCases.Api.Data.MasterMigrations
{
    /// <inheritdoc />
    public partial class CompositeEmailLookupKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_UserEmailLookups",
                table: "UserEmailLookups");

            migrationBuilder.AddPrimaryKey(
                name: "PK_UserEmailLookups",
                table: "UserEmailLookups",
                columns: new[] { "NormalizedEmail", "AgreementNumber" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_UserEmailLookups",
                table: "UserEmailLookups");

            migrationBuilder.AddPrimaryKey(
                name: "PK_UserEmailLookups",
                table: "UserEmailLookups",
                column: "NormalizedEmail");
        }
    }
}
