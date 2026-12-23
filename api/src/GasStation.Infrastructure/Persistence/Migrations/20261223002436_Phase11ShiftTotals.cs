using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GasStation.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase11ShiftTotals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CardTotal",
                table: "Shifts",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MeterCardAmount",
                table: "Shifts",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SalesEntry",
                table: "Branches",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "EverySale");

            migrationBuilder.AddColumn<Guid>(
                name: "ShiftId",
                table: "BankEntries",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MeterSales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShiftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessDay = table.Column<DateOnly>(type: "date", nullable: false),
                    SoldAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NozzleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TankId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FuelProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    NetAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    VatAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeterSales", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MeterSales_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MeterSales_FuelProducts_FuelProductId",
                        column: x => x.FuelProductId,
                        principalTable: "FuelProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MeterSales_Nozzles_NozzleId",
                        column: x => x.NozzleId,
                        principalTable: "Nozzles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MeterSales_Shifts_ShiftId",
                        column: x => x.ShiftId,
                        principalTable: "Shifts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MeterSales_Tanks_TankId",
                        column: x => x.TankId,
                        principalTable: "Tanks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BankEntries_ShiftId",
                table: "BankEntries",
                column: "ShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_MeterSales_BranchId_BusinessDay",
                table: "MeterSales",
                columns: new[] { "BranchId", "BusinessDay" });

            migrationBuilder.CreateIndex(
                name: "IX_MeterSales_FuelProductId",
                table: "MeterSales",
                column: "FuelProductId");

            migrationBuilder.CreateIndex(
                name: "IX_MeterSales_NozzleId",
                table: "MeterSales",
                column: "NozzleId");

            migrationBuilder.CreateIndex(
                name: "IX_MeterSales_ShiftId_NozzleId",
                table: "MeterSales",
                columns: new[] { "ShiftId", "NozzleId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeterSales_TankId_SoldAt",
                table: "MeterSales",
                columns: new[] { "TankId", "SoldAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_BankEntries_Shifts_ShiftId",
                table: "BankEntries",
                column: "ShiftId",
                principalTable: "Shifts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BankEntries_Shifts_ShiftId",
                table: "BankEntries");

            migrationBuilder.DropTable(
                name: "MeterSales");

            migrationBuilder.DropIndex(
                name: "IX_BankEntries_ShiftId",
                table: "BankEntries");

            migrationBuilder.DropColumn(
                name: "CardTotal",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "MeterCardAmount",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "SalesEntry",
                table: "Branches");

            migrationBuilder.DropColumn(
                name: "ShiftId",
                table: "BankEntries");
        }
    }
}
