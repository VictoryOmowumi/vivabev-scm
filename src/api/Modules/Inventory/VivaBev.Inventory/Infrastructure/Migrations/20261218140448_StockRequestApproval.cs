using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VivaBev.Inventory.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class StockRequestApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                schema: "inventory",
                table: "stock_requests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BudgetFiscalYear",
                schema: "inventory",
                table: "stock_requests",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EstimatedValue",
                schema: "inventory",
                table: "stock_requests",
                type: "decimal(19,2)",
                precision: 19,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                schema: "inventory",
                table: "stock_requests");

            migrationBuilder.DropColumn(
                name: "BudgetFiscalYear",
                schema: "inventory",
                table: "stock_requests");

            migrationBuilder.DropColumn(
                name: "EstimatedValue",
                schema: "inventory",
                table: "stock_requests");
        }
    }
}
