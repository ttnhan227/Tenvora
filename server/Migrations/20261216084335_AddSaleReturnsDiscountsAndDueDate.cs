using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tenvora.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddSaleReturnsDiscountsAndDueDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DiscountAmount",
                table: "Sales",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "DueDate",
                table: "Sales",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ReturnedAmount",
                table: "Sales",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "SaleReturns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    SaleId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReturnNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ReturnDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TotalReturnAmount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    RestockInventory = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleReturns", x => x.Id);
                    table.UniqueConstraint("AK_SaleReturns_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_SaleReturns_Total_Positive", "\"TotalReturnAmount\" > 0");
                    table.ForeignKey(
                        name: "FK_SaleReturns_Customers_TenantId_CustomerId",
                        columns: x => new { x.TenantId, x.CustomerId },
                        principalTable: "Customers",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleReturns_Sales_TenantId_SaleId_CustomerId",
                        columns: x => new { x.TenantId, x.SaleId, x.CustomerId },
                        principalTable: "Sales",
                        principalColumns: new[] { "TenantId", "Id", "CustomerId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SaleReturnItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    SaleReturnId = table.Column<Guid>(type: "uuid", nullable: false),
                    SaleItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Unit = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    LineTotal = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleReturnItems", x => x.Id);
                    table.CheckConstraint("CK_SaleReturnItems_PositiveValues", "\"Quantity\" > 0 AND \"UnitPrice\" >= 0 AND \"LineTotal\" >= 0");
                    table.ForeignKey(
                        name: "FK_SaleReturnItems_Products_TenantId_ProductId",
                        columns: x => new { x.TenantId, x.ProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleReturnItems_SaleItems_SaleItemId",
                        column: x => x.SaleItemId,
                        principalTable: "SaleItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleReturnItems_SaleReturns_TenantId_SaleReturnId",
                        columns: x => new { x.TenantId, x.SaleReturnId },
                        principalTable: "SaleReturns",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturnItems_SaleItemId",
                table: "SaleReturnItems",
                column: "SaleItemId");

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturnItems_TenantId_ProductId",
                table: "SaleReturnItems",
                columns: new[] { "TenantId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturnItems_TenantId_SaleItemId",
                table: "SaleReturnItems",
                columns: new[] { "TenantId", "SaleItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturnItems_TenantId_SaleReturnId",
                table: "SaleReturnItems",
                columns: new[] { "TenantId", "SaleReturnId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturns_TenantId_CustomerId_ReturnDate",
                table: "SaleReturns",
                columns: new[] { "TenantId", "CustomerId", "ReturnDate" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturns_TenantId_IdempotencyKey",
                table: "SaleReturns",
                columns: new[] { "TenantId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturns_TenantId_ReturnNumber",
                table: "SaleReturns",
                columns: new[] { "TenantId", "ReturnNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturns_TenantId_SaleId",
                table: "SaleReturns",
                columns: new[] { "TenantId", "SaleId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturns_TenantId_SaleId_CustomerId",
                table: "SaleReturns",
                columns: new[] { "TenantId", "SaleId", "CustomerId" });

            if (migrationBuilder.ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL")
            {
                migrationBuilder.Sql(@"
DO $$
BEGIN
    ALTER TABLE ""SaleReturns"" ENABLE ROW LEVEL SECURITY;
    ALTER TABLE ""SaleReturns"" FORCE ROW LEVEL SECURITY;
    DROP POLICY IF EXISTS ""SaleReturns_tenant_isolation"" ON ""SaleReturns"";
    CREATE POLICY ""SaleReturns_tenant_isolation"" ON ""SaleReturns""
        FOR ALL
        USING (
            NULLIF(current_setting('app.current_tenant_id', true), '') IS NOT NULL
            AND ""TenantId""::text = current_setting('app.current_tenant_id', true)
        )
        WITH CHECK (
            NULLIF(current_setting('app.current_tenant_id', true), '') IS NOT NULL
            AND ""TenantId""::text = current_setting('app.current_tenant_id', true)
        );

    ALTER TABLE ""SaleReturnItems"" ENABLE ROW LEVEL SECURITY;
    ALTER TABLE ""SaleReturnItems"" FORCE ROW LEVEL SECURITY;
    DROP POLICY IF EXISTS ""SaleReturnItems_tenant_isolation"" ON ""SaleReturnItems"";
    CREATE POLICY ""SaleReturnItems_tenant_isolation"" ON ""SaleReturnItems""
        FOR ALL
        USING (
            NULLIF(current_setting('app.current_tenant_id', true), '') IS NOT NULL
            AND ""TenantId""::text = current_setting('app.current_tenant_id', true)
        )
        WITH CHECK (
            NULLIF(current_setting('app.current_tenant_id', true), '') IS NOT NULL
            AND ""TenantId""::text = current_setting('app.current_tenant_id', true)
        );
END $$;");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SaleReturnItems");

            migrationBuilder.DropTable(
                name: "SaleReturns");

            migrationBuilder.DropColumn(
                name: "DiscountAmount",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "DueDate",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "ReturnedAmount",
                table: "Sales");
        }
    }
}
