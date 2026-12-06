using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyGroceries.Data.Migrations
{
    /// <inheritdoc />
    public partial class SightingBasisConditionsClaimedPrice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Basis",
                table: "Sightings",
                type: "TEXT",
                maxLength: 16,
                nullable: false,
                defaultValue: "Package");

            migrationBuilder.AddColumn<decimal>(
                name: "ClaimedRegularPrice",
                table: "Sightings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConditionKind",
                table: "Sightings",
                type: "TEXT",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ConditionQuantity",
                table: "Sightings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConditionText",
                table: "Sightings",
                type: "TEXT",
                maxLength: 60,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Basis",
                table: "Sightings");

            migrationBuilder.DropColumn(
                name: "ClaimedRegularPrice",
                table: "Sightings");

            migrationBuilder.DropColumn(
                name: "ConditionKind",
                table: "Sightings");

            migrationBuilder.DropColumn(
                name: "ConditionQuantity",
                table: "Sightings");

            migrationBuilder.DropColumn(
                name: "ConditionText",
                table: "Sightings");
        }
    }
}
