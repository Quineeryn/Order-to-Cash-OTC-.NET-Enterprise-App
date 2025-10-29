using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OtcLite.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerRowVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "Rowversion",
                table: "Customers",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Rowversion",
                table: "Customers");
        }
    }
}
