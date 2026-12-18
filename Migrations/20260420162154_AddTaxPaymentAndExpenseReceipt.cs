using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinAlys.Migrations
{
    /// <inheritdoc />
    public partial class AddTaxPaymentAndExpenseReceipt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApprovalStatus",
                table: "Expenses",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Onaylandı");

            migrationBuilder.AddColumn<string>(
                name: "ReceiptRef",
                table: "Expenses",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TaxPayments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TaxType = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    PeriodLabel = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Accrued = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Paid = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Remaining = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    DueDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxPayments", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TaxPayments");

            migrationBuilder.DropColumn(
                name: "ApprovalStatus",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "ReceiptRef",
                table: "Expenses");
        }
    }
}
