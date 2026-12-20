using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Savings.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261220022938_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Accounts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                OwnerName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                Cash = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                Version = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Accounts", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Funds",
            columns: table => new
            {
                Code = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                UnitPrice = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Funds", x => x.Code);
            });

        migrationBuilder.CreateTable(
            name: "Deposits",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Amount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                AccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                IdempotencyKey = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                RequestFingerprint = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Deposits", x => x.Id);
                table.ForeignKey(
                    name: "FK_Deposits_Accounts_AccountId",
                    column: x => x.AccountId,
                    principalTable: "Accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Holding",
            columns: table => new
            {
                AccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                FundCode = table.Column<string>(type: "TEXT", nullable: false),
                Units = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Holding", x => new { x.AccountId, x.FundCode });
                table.ForeignKey(
                    name: "FK_Holding_Accounts_AccountId",
                    column: x => x.AccountId,
                    principalTable: "Accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Holding_Funds_FundCode",
                    column: x => x.FundCode,
                    principalTable: "Funds",
                    principalColumn: "Code",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Orders",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                FundCode = table.Column<string>(type: "TEXT", nullable: false),
                Side = table.Column<string>(type: "TEXT", maxLength: 4, nullable: false),
                Units = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                UnitPrice = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                CashAmount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                AccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                IdempotencyKey = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                RequestFingerprint = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Orders", x => x.Id);
                table.ForeignKey(
                    name: "FK_Orders_Accounts_AccountId",
                    column: x => x.AccountId,
                    principalTable: "Accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Orders_Funds_FundCode",
                    column: x => x.FundCode,
                    principalTable: "Funds",
                    principalColumn: "Code",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "Funds",
            columns: new[] { "Code", "Name", "UnitPrice" },
            values: new object[,]
            {
                { "BONDS", "Euro Government Bond Fund", 98.75m },
                { "GREEN", "Sustainable Equity Fund", 54.20m },
                { "WORLD", "World Index Fund", 125.40m }
            });

        migrationBuilder.CreateIndex(
            name: "IX_Deposits_AccountId_CreatedAtUtc",
            table: "Deposits",
            columns: new[] { "AccountId", "CreatedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_Deposits_AccountId_IdempotencyKey",
            table: "Deposits",
            columns: new[] { "AccountId", "IdempotencyKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Holding_FundCode",
            table: "Holding",
            column: "FundCode");

        migrationBuilder.CreateIndex(
            name: "IX_Orders_AccountId_CreatedAtUtc",
            table: "Orders",
            columns: new[] { "AccountId", "CreatedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_Orders_AccountId_IdempotencyKey",
            table: "Orders",
            columns: new[] { "AccountId", "IdempotencyKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Orders_FundCode",
            table: "Orders",
            column: "FundCode");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Deposits");

        migrationBuilder.DropTable(
            name: "Holding");

        migrationBuilder.DropTable(
            name: "Orders");

        migrationBuilder.DropTable(
            name: "Accounts");

        migrationBuilder.DropTable(
            name: "Funds");
    }
}
