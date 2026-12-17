using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Receptionist.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261217110317_AddCallLog : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CallLogs",
            columns: table => new
            {
                CallId = table.Column<string>(type: "TEXT", nullable: false),
                TenantId = table.Column<string>(type: "TEXT", nullable: false),
                StartedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                EndedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                Outcome = table.Column<string>(type: "TEXT", nullable: false),
                ConfirmationId = table.Column<string>(type: "TEXT", nullable: true),
                CallerPhone = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CallLogs", x => x.CallId);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CallLogs_TenantId_StartedUtc",
            table: "CallLogs",
            columns: new[] { "TenantId", "StartedUtc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CallLogs");
    }
}
