using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Receptionist.Infrastructure.Migrations.SqlServer;

/// <inheritdoc />
public partial class _20261226123116_AddCallCostColumns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "DurationSeconds",
            table: "CallLogs",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "InputTokens",
            table: "CallLogs",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<decimal>(
            name: "LlmCostUsd",
            table: "CallLogs",
            type: "decimal(12,5)",
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<int>(
            name: "OutputTokens",
            table: "CallLogs",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<decimal>(
            name: "SpeechCostUsd",
            table: "CallLogs",
            type: "decimal(12,5)",
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "TelephonyCostUsd",
            table: "CallLogs",
            type: "decimal(12,5)",
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<int>(
            name: "TtsCharacters",
            table: "CallLogs",
            type: "int",
            nullable: false,
            defaultValue: 0);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "DurationSeconds",
            table: "CallLogs");

        migrationBuilder.DropColumn(
            name: "InputTokens",
            table: "CallLogs");

        migrationBuilder.DropColumn(
            name: "LlmCostUsd",
            table: "CallLogs");

        migrationBuilder.DropColumn(
            name: "OutputTokens",
            table: "CallLogs");

        migrationBuilder.DropColumn(
            name: "SpeechCostUsd",
            table: "CallLogs");

        migrationBuilder.DropColumn(
            name: "TelephonyCostUsd",
            table: "CallLogs");

        migrationBuilder.DropColumn(
            name: "TtsCharacters",
            table: "CallLogs");
    }
}
