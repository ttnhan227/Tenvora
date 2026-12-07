using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tenvora.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddTransactionCorrectionAndPaymentBatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ReplacedBySaleId",
                table: "Sales",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReplacesSaleId",
                table: "Sales",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReplacedByPurchaseId",
                table: "Purchases",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReplacesPurchaseId",
                table: "Purchases",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PaymentBatchId",
                table: "PurchasePayments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PaymentBatchId",
                table: "BusinessPayments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sales_TenantId_ReplacedBySaleId",
                table: "Sales",
                columns: new[] { "TenantId", "ReplacedBySaleId" });

            migrationBuilder.CreateIndex(
                name: "IX_Sales_TenantId_ReplacesSaleId",
                table: "Sales",
                columns: new[] { "TenantId", "ReplacesSaleId" });

            migrationBuilder.CreateIndex(
                name: "IX_Purchases_TenantId_ReplacedByPurchaseId",
                table: "Purchases",
                columns: new[] { "TenantId", "ReplacedByPurchaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_Purchases_TenantId_ReplacesPurchaseId",
                table: "Purchases",
                columns: new[] { "TenantId", "ReplacesPurchaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchasePayments_TenantId_PaymentBatchId",
                table: "PurchasePayments",
                columns: new[] { "TenantId", "PaymentBatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_BusinessPayments_TenantId_PaymentBatchId",
                table: "BusinessPayments",
                columns: new[] { "TenantId", "PaymentBatchId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Sales_TenantId_ReplacedBySaleId",
                table: "Sales");

            migrationBuilder.DropIndex(
                name: "IX_Sales_TenantId_ReplacesSaleId",
                table: "Sales");

            migrationBuilder.DropIndex(
                name: "IX_Purchases_TenantId_ReplacedByPurchaseId",
                table: "Purchases");

            migrationBuilder.DropIndex(
                name: "IX_Purchases_TenantId_ReplacesPurchaseId",
                table: "Purchases");

            migrationBuilder.DropIndex(
                name: "IX_PurchasePayments_TenantId_PaymentBatchId",
                table: "PurchasePayments");

            migrationBuilder.DropIndex(
                name: "IX_BusinessPayments_TenantId_PaymentBatchId",
                table: "BusinessPayments");

            migrationBuilder.DropColumn(
                name: "ReplacedBySaleId",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "ReplacesSaleId",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "ReplacedByPurchaseId",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "ReplacesPurchaseId",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "PaymentBatchId",
                table: "PurchasePayments");

            migrationBuilder.DropColumn(
                name: "PaymentBatchId",
                table: "BusinessPayments");
        }
    }
}
