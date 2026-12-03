using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuanLyNhaTro.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceManagementAndRemoveLegacyFees : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GarbageFee",
                table: "SystemConfigs");

            migrationBuilder.DropColumn(
                name: "WifiFee",
                table: "SystemConfigs");

            migrationBuilder.DropColumn(
                name: "GarbageFee",
                table: "MoveOutSettlements");

            migrationBuilder.DropColumn(
                name: "GarbageFee",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "WifiFee",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "GarbageFee",
                table: "InvoicePeriodConfigs");

            migrationBuilder.DropColumn(
                name: "WifiFee",
                table: "InvoicePeriodConfigs");

            migrationBuilder.CreateTable(
                name: "Services",
                columns: table => new
                {
                    ServiceId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServiceCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ServiceName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    UnitName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    DefaultPrice = table.Column<decimal>(type: "decimal(18,2)", nullable: false, defaultValue: 0m),
                    DefaultFreeQuantity = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    IsMandatory = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Services", x => x.ServiceId);
                    table.CheckConstraint("CK_Services_DefaultFreeQuantity", "[DefaultFreeQuantity] >= 0");
                    table.CheckConstraint("CK_Services_DefaultPrice", "[DefaultPrice] >= 0");
                });

            migrationBuilder.CreateTable(
                name: "ContractServices",
                columns: table => new
                {
                    ContractServiceId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ContractId = table.Column<int>(type: "int", nullable: false),
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    PreviousContractServiceId = table.Column<int>(type: "int", nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                    FreeQuantity = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    StartDate = table.Column<DateTime>(type: "date", nullable: false),
                    EndDate = table.Column<DateTime>(type: "date", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractServices", x => x.ContractServiceId);
                    table.CheckConstraint("CK_ContractServices_DateRange", "[EndDate] IS NULL OR [EndDate] >= [StartDate]");
                    table.CheckConstraint("CK_ContractServices_FreeQuantity", "[FreeQuantity] >= 0");
                    table.CheckConstraint("CK_ContractServices_Quantity", "[Quantity] >= 1");
                    table.CheckConstraint("CK_ContractServices_UnitPrice", "[UnitPrice] >= 0");
                    table.ForeignKey(
                        name: "FK_ContractServices_ContractServices_PreviousContractServiceId",
                        column: x => x.PreviousContractServiceId,
                        principalTable: "ContractServices",
                        principalColumn: "ContractServiceId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractServices_RentalContracts_ContractId",
                        column: x => x.ContractId,
                        principalTable: "RentalContracts",
                        principalColumn: "ContractId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractServices_Services_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "Services",
                        principalColumn: "ServiceId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InvoiceServiceItems",
                columns: table => new
                {
                    InvoiceServiceItemId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InvoiceId = table.Column<int>(type: "int", nullable: false),
                    ContractServiceId = table.Column<int>(type: "int", nullable: false),
                    ServiceNameSnapshot = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    UnitNameSnapshot = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                    FreeQuantitySnapshot = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    UnitPriceSnapshot = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvoiceServiceItems", x => x.InvoiceServiceItemId);
                    table.CheckConstraint("CK_InvoiceServiceItems_Amount", "[Amount] >= 0");
                    table.CheckConstraint("CK_InvoiceServiceItems_FreeQuantitySnapshot", "[FreeQuantitySnapshot] >= 0");
                    table.CheckConstraint("CK_InvoiceServiceItems_Quantity", "[Quantity] >= 1");
                    table.CheckConstraint("CK_InvoiceServiceItems_UnitPriceSnapshot", "[UnitPriceSnapshot] >= 0");
                    table.ForeignKey(
                        name: "FK_InvoiceServiceItems_ContractServices_ContractServiceId",
                        column: x => x.ContractServiceId,
                        principalTable: "ContractServices",
                        principalColumn: "ContractServiceId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InvoiceServiceItems_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "InvoiceId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContractServices_ContractId_ServiceId_Open",
                table: "ContractServices",
                columns: new[] { "ContractId", "ServiceId" },
                unique: true,
                filter: "[EndDate] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ContractServices_ContractId_ServiceId_StartDate_EndDate",
                table: "ContractServices",
                columns: new[] { "ContractId", "ServiceId", "StartDate", "EndDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ContractServices_PreviousContractServiceId",
                table: "ContractServices",
                column: "PreviousContractServiceId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractServices_ServiceId",
                table: "ContractServices",
                column: "ServiceId");

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceServiceItems_ContractServiceId",
                table: "InvoiceServiceItems",
                column: "ContractServiceId");

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceServiceItems_InvoiceId_ContractServiceId",
                table: "InvoiceServiceItems",
                columns: new[] { "InvoiceId", "ContractServiceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Services_ServiceCode",
                table: "Services",
                column: "ServiceCode",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InvoiceServiceItems");

            migrationBuilder.DropTable(
                name: "ContractServices");

            migrationBuilder.DropTable(
                name: "Services");

            migrationBuilder.AddColumn<decimal>(
                name: "GarbageFee",
                table: "SystemConfigs",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "WifiFee",
                table: "SystemConfigs",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "GarbageFee",
                table: "MoveOutSettlements",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "GarbageFee",
                table: "Invoices",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "WifiFee",
                table: "Invoices",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "GarbageFee",
                table: "InvoicePeriodConfigs",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "WifiFee",
                table: "InvoicePeriodConfigs",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);
        }
    }
}
