using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KurTakip.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPriceAlertNotification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PriceAlertNotification",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BankCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CurrencyId = table.Column<int>(type: "int", nullable: false),
                    Direction = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    AlertDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ThresholdPercent = table.Column<decimal>(type: "decimal(9,4)", precision: 9, scale: 4, nullable: false),
                    ReferencePrice = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    ReferenceDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    PriceDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ChangePercent = table.Column<decimal>(type: "decimal(9,4)", precision: 9, scale: 4, nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PriceAlertNotification", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PriceAlertNotification_Currency_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currency",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PriceAlertNotification_CurrencyId",
                table: "PriceAlertNotification",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "UX_PriceAlertNotification_Bank_Currency_Direction_Date",
                table: "PriceAlertNotification",
                columns: new[] { "BankCode", "CurrencyId", "Direction", "AlertDate" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PriceAlertNotification");
        }
    }
}
