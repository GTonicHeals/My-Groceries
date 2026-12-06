using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyGroceries.Data.Migrations
{
    /// <inheritdoc />
    public partial class ItemSoldAsAndConversion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Conversion",
                table: "Items",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SoldAs",
                table: "Items",
                type: "TEXT",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            // Existing Items were all sold as their Product's Measure.
            migrationBuilder.Sql("UPDATE Items SET SoldAs = (SELECT Measure FROM Products WHERE Products.Id = Items.ProductId)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Conversion",
                table: "Items");

            migrationBuilder.DropColumn(
                name: "SoldAs",
                table: "Items");
        }
    }
}
