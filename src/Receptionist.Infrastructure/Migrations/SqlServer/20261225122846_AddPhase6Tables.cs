using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Receptionist.Infrastructure.Migrations.SqlServer;

/// <inheritdoc />
public partial class _20261225122846_AddPhase6Tables : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CaregiverCallouts",
            columns: table => new
            {
                ReferenceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CallId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                CaregiverId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                CaregiverName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                CaregiverPhone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                PatientAssignment = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ShiftDate = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Reason = table.Column<string>(type: "nvarchar(max)", nullable: false),
                NotifiedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                OwnerNotes = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CaregiverCallouts", x => x.ReferenceId);
            });

        migrationBuilder.CreateTable(
            name: "ClientInquiries",
            columns: table => new
            {
                ReferenceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CallId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                ClientName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ContactPhone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ContactEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                ServiceLocation = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                CareRequirements = table.Column<string>(type: "nvarchar(max)", nullable: false),
                PreferredSchedule = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                PaymentOrInsurance = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                OwnerNotes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ClientInquiries", x => x.ReferenceId);
            });

        migrationBuilder.CreateTable(
            name: "Complaints",
            columns: table => new
            {
                ReferenceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CallId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                CallerName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                CallerPhone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                Category = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                AssignedDepartment = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Severity = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ResolutionNotes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                ResolvedUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Complaints", x => x.ReferenceId);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CaregiverCallouts_TenantId_Status_NotifiedUtc",
            table: "CaregiverCallouts",
            columns: new[] { "TenantId", "Status", "NotifiedUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_ClientInquiries_TenantId_Status_CreatedUtc",
            table: "ClientInquiries",
            columns: new[] { "TenantId", "Status", "CreatedUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_Complaints_TenantId_Status_CreatedUtc",
            table: "Complaints",
            columns: new[] { "TenantId", "Status", "CreatedUtc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CaregiverCallouts");

        migrationBuilder.DropTable(
            name: "ClientInquiries");

        migrationBuilder.DropTable(
            name: "Complaints");
    }
}
