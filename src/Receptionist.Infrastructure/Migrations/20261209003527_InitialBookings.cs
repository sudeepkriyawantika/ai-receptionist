using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Receptionist.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261209003527_InitialBookings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Bookings",
            columns: table => new
            {
                ConfirmationId = table.Column<string>(type: "TEXT", nullable: false),
                TenantId = table.Column<string>(type: "TEXT", nullable: false),
                ServiceId = table.Column<string>(type: "TEXT", nullable: false),
                StartUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                EndUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                CallerName = table.Column<string>(type: "TEXT", nullable: false),
                CallerPhone = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Bookings", x => x.ConfirmationId);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Bookings_TenantId_ServiceId_StartUtc",
            table: "Bookings",
            columns: new[] { "TenantId", "ServiceId", "StartUtc" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Bookings");
    }
}
