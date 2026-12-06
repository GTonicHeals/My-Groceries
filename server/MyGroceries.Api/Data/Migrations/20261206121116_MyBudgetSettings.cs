using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyGroceries.Data.Migrations
{
    /// <inheritdoc />
    public partial class MyBudgetSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MyBudgetAddress",
                table: "AccountSettings",
                type: "TEXT",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "MyBudgetCategory",
                table: "AccountSettings",
                type: "TEXT",
                maxLength: 100,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MyBudgetAddress",
                table: "AccountSettings");

            migrationBuilder.DropColumn(
                name: "MyBudgetCategory",
                table: "AccountSettings");
        }
    }
}
