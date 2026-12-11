using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GlowCare.Infrastructure.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class AddA3DeliveryFees : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DeliveryFee",
                table: "Orders",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "EstimatedDeliveryTimeMinutes",
                table: "Orders",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "DefaultDeliveryFee",
                table: "Accounts",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "DefaultDeliveryTimeMinutes",
                table: "Accounts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "StoreAreaDeliveryFees",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreOwnerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AreaCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Fee = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    EstimatedDeliveryMinutes = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreAreaDeliveryFees", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StoreAreaDeliveryFees_Accounts_StoreOwnerId",
                        column: x => x.StoreOwnerId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StoreAreaDeliveryFees_StoreOwnerId_AreaCode",
                table: "StoreAreaDeliveryFees",
                columns: new[] { "StoreOwnerId", "AreaCode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StoreAreaDeliveryFees");

            migrationBuilder.DropColumn(
                name: "DeliveryFee",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "EstimatedDeliveryTimeMinutes",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DefaultDeliveryFee",
                table: "Accounts");

            migrationBuilder.DropColumn(
                name: "DefaultDeliveryTimeMinutes",
                table: "Accounts");
        }
    }
}
