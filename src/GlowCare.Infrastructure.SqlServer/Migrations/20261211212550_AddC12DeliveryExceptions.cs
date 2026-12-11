using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GlowCare.Infrastructure.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class AddC12DeliveryExceptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeliveryExceptionAt",
                table: "Orders",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryExceptionReason",
                table: "Orders",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeliveryResolutionAt",
                table: "Orders",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DeliveryResolutionBy",
                table: "Orders",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryResolutionNote",
                table: "Orders",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryResolutionStatus",
                table: "Orders",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReturnToStoreAt",
                table: "Orders",
                type: "datetimeoffset",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DeliveryExceptionAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryExceptionReason",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryResolutionAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryResolutionBy",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryResolutionNote",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryResolutionStatus",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ReturnToStoreAt",
                table: "Orders");
        }
    }
}
