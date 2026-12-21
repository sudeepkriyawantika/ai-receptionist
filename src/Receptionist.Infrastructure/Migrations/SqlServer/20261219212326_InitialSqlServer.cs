using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Receptionist.Infrastructure.Migrations.SqlServer;

/// <inheritdoc />
public partial class _20261219212326_InitialSqlServer : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Bookings",
            columns: table => new
            {
                ConfirmationId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                ServiceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                StartUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                EndUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                CallerName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                CallerPhone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ExternalEventId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Bookings", x => x.ConfirmationId);
            });

        migrationBuilder.CreateTable(
            name: "CalendarTokens",
            columns: table => new
            {
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Provider = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                DataKey = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                Ciphertext = table.Column<string>(type: "nvarchar(max)", nullable: false),
                UpdatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CalendarTokens", x => new { x.TenantId, x.Provider, x.DataKey });
            });

        migrationBuilder.CreateTable(
            name: "CallLogs",
            columns: table => new
            {
                CallId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                StartedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                EndedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                Outcome = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ConfirmationId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                CallerPhone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                ReferenceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                FlowType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CallLogs", x => x.CallId);
            });

        migrationBuilder.CreateTable(
            name: "Embeddings",
            columns: table => new
            {
                Key = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                Vector = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Embeddings", x => x.Key);
            });

        migrationBuilder.CreateTable(
            name: "JobApplications",
            columns: table => new
            {
                ReferenceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CallId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                ApplicantName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Phone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                Certification = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                YearsExperience = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                PreferredCounties = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                EmploymentType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ResumeLinkSentUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                ResumeUploadTokenHash = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                ResumeUploadTokenExpiresUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                ResumeBlobPath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                ResumeFileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                ResumeContentType = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                ResumeSizeBytes = table.Column<long>(type: "bigint", nullable: true),
                ResumeUploadedUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                OwnerNotes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_JobApplications", x => x.ReferenceId);
            });

        migrationBuilder.CreateTable(
            name: "PatientMessages",
            columns: table => new
            {
                ReferenceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CallId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                CallerName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                CallerPhone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                PatientName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                Category = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                Priority = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                MessageText = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                OwnerNotes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                ResolvedUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PatientMessages", x => x.ReferenceId);
            });

        migrationBuilder.CreateTable(
            name: "PortalAuditLogs",
            columns: table => new
            {
                Id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                Action = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                TargetType = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                TargetId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                TimestampUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PortalAuditLogs", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ProviderReferrals",
            columns: table => new
            {
                ReferenceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CallId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                ProviderName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                CompanyName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ProviderPhone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                ProviderEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                PreferredFollowUp = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                PatientName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                PatientId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                PatientCity = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                ProblemSummary = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                OwnerNotes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProviderReferrals", x => x.ReferenceId);
            });

        migrationBuilder.CreateTable(
            name: "TenantConfigs",
            columns: table => new
            {
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Json = table.Column<string>(type: "nvarchar(max)", nullable: false),
                UpdatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TenantConfigs", x => x.TenantId);
            });

        migrationBuilder.CreateTable(
            name: "TenantUserMemberships",
            columns: table => new
            {
                Id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Role = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
                InvitedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TenantUserMemberships", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "TrainingCourses",
            columns: table => new
            {
                CourseId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                DurationMinutes = table.Column<int>(type: "int", nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrainingCourses", x => x.CourseId);
            });

        migrationBuilder.CreateTable(
            name: "TrainingEnrollments",
            columns: table => new
            {
                EnrollmentId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                ReferenceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                SessionId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CourseId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CallerName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                CallerPhone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                CallerEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                WaitlistPosition = table.Column<int>(type: "int", nullable: true),
                CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrainingEnrollments", x => x.EnrollmentId);
            });

        migrationBuilder.CreateTable(
            name: "TrainingSessions",
            columns: table => new
            {
                SessionId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CourseId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                StartUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                EndUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                MaxCapacity = table.Column<int>(type: "int", nullable: false),
                LocationOrLink = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                ExternalCalendarEventId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                IsCancelled = table.Column<bool>(type: "bit", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrainingSessions", x => x.SessionId);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Bookings_TenantId_ServiceId_StartUtc",
            table: "Bookings",
            columns: new[] { "TenantId", "ServiceId", "StartUtc" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CallLogs_TenantId_StartedUtc",
            table: "CallLogs",
            columns: new[] { "TenantId", "StartedUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_JobApplications_ResumeUploadTokenHash",
            table: "JobApplications",
            column: "ResumeUploadTokenHash");

        migrationBuilder.CreateIndex(
            name: "IX_JobApplications_TenantId_Status_CreatedUtc",
            table: "JobApplications",
            columns: new[] { "TenantId", "Status", "CreatedUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_PatientMessages_TenantId_Priority_Status_CreatedUtc",
            table: "PatientMessages",
            columns: new[] { "TenantId", "Priority", "Status", "CreatedUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_PortalAuditLogs_TenantId_TimestampUtc",
            table: "PortalAuditLogs",
            columns: new[] { "TenantId", "TimestampUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_ProviderReferrals_TenantId_Status_CreatedUtc",
            table: "ProviderReferrals",
            columns: new[] { "TenantId", "Status", "CreatedUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_TenantUserMemberships_TenantId_IsActive",
            table: "TenantUserMemberships",
            columns: new[] { "TenantId", "IsActive" });

        migrationBuilder.CreateIndex(
            name: "IX_TenantUserMemberships_UserId_TenantId",
            table: "TenantUserMemberships",
            columns: new[] { "UserId", "TenantId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TrainingCourses_TenantId_IsActive",
            table: "TrainingCourses",
            columns: new[] { "TenantId", "IsActive" });

        migrationBuilder.CreateIndex(
            name: "IX_TrainingEnrollments_ReferenceId",
            table: "TrainingEnrollments",
            column: "ReferenceId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TrainingEnrollments_TenantId_SessionId_CallerPhone",
            table: "TrainingEnrollments",
            columns: new[] { "TenantId", "SessionId", "CallerPhone" },
            unique: true,
            filter: "[Status] IN ('Confirmed', 'Waitlisted')");

        migrationBuilder.CreateIndex(
            name: "IX_TrainingEnrollments_TenantId_SessionId_Status",
            table: "TrainingEnrollments",
            columns: new[] { "TenantId", "SessionId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_TrainingSessions_TenantId_CourseId_StartUtc",
            table: "TrainingSessions",
            columns: new[] { "TenantId", "CourseId", "StartUtc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Bookings");

        migrationBuilder.DropTable(
            name: "CalendarTokens");

        migrationBuilder.DropTable(
            name: "CallLogs");

        migrationBuilder.DropTable(
            name: "Embeddings");

        migrationBuilder.DropTable(
            name: "JobApplications");

        migrationBuilder.DropTable(
            name: "PatientMessages");

        migrationBuilder.DropTable(
            name: "PortalAuditLogs");

        migrationBuilder.DropTable(
            name: "ProviderReferrals");

        migrationBuilder.DropTable(
            name: "TenantConfigs");

        migrationBuilder.DropTable(
            name: "TenantUserMemberships");

        migrationBuilder.DropTable(
            name: "TrainingCourses");

        migrationBuilder.DropTable(
            name: "TrainingEnrollments");

        migrationBuilder.DropTable(
            name: "TrainingSessions");
    }
}
