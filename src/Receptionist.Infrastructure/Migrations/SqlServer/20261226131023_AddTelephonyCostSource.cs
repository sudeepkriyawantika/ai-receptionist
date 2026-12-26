using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Receptionist.Infrastructure.Migrations.SqlServer;

/// <inheritdoc />
public partial class _20261226131023_AddTelephonyCostSource : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "TelephonyCostSource",
            table: "CallLogs",
            type: "nvarchar(16)",
            maxLength: 16,
            nullable: false,
            defaultValue: "Estimated");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "TelephonyCostSource",
            table: "CallLogs");
    }
}
