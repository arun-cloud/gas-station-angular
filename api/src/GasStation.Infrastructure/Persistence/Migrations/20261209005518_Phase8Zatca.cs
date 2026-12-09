using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GasStation.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase8Zatca : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "InvoiceHash",
                table: "SaleInvoices",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreviousHash",
                table: "SaleInvoices",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastHash",
                table: "InvoiceSequences",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "InvoiceHash",
                table: "SaleInvoices");

            migrationBuilder.DropColumn(
                name: "PreviousHash",
                table: "SaleInvoices");

            migrationBuilder.DropColumn(
                name: "LastHash",
                table: "InvoiceSequences");
        }
    }
}
