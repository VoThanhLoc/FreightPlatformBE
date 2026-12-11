using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Drivers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialDrivers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "drivers");

            migrationBuilder.CreateTable(
                name: "ConcurrencyLocks",
                schema: "drivers",
                columns: table => new
                {
                    Scope = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    ScopeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConcurrencyLocks", x => new { x.Scope, x.ScopeId });
                });

            migrationBuilder.CreateTable(
                name: "DriverAuditEntries",
                schema: "drivers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DriverId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    TargetResourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Details = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverAuditEntries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Drivers",
                schema: "drivers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DriverCode = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    StatusReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ProfessionalSinceYear = table.Column<int>(type: "int", nullable: true),
                    HomeBase = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Drivers", x => x.Id);
                    table.CheckConstraint("CK_Drivers_ProfessionalSinceYear", "[ProfessionalSinceYear] IS NULL OR [ProfessionalSinceYear] >= 1950");
                });

            migrationBuilder.CreateTable(
                name: "LicenseClasses",
                schema: "drivers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Regime = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    MaxVehicleGrossWeight = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    MaxTrailerGrossWeight = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    AllowsSemiTrailer = table.Column<bool>(type: "bit", nullable: false),
                    HasExpiry = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LicenseClasses", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DriverAffiliations",
                schema: "drivers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DriverId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AffiliationType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    StatusReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LastChangedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverAffiliations", x => x.Id);
                    table.CheckConstraint("CK_DriverAffiliations_Period", "[EndDate] IS NULL OR [EndDate] >= [StartDate]");
                    table.ForeignKey(
                        name: "FK_DriverAffiliations_Drivers_DriverId",
                        column: x => x.DriverId,
                        principalSchema: "drivers",
                        principalTable: "Drivers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DriverDocuments",
                schema: "drivers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DriverId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    FileStorageKey = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: false),
                    OriginalFileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    FileSize = table.Column<long>(type: "bigint", nullable: false),
                    IssuedAt = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpiresAt = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UploadedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverDocuments", x => x.Id);
                    table.CheckConstraint("CK_DriverDocuments_Dates", "[ExpiresAt] IS NULL OR [IssuedAt] IS NULL OR [ExpiresAt] >= [IssuedAt]");
                    table.CheckConstraint("CK_DriverDocuments_FileSize", "[FileSize] > 0");
                    table.ForeignKey(
                        name: "FK_DriverDocuments_Drivers_DriverId",
                        column: x => x.DriverId,
                        principalSchema: "drivers",
                        principalTable: "Drivers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DriverVehicleAssignments",
                schema: "drivers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DriverId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignedByPartyType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    AssignedByPartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignmentType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    EndReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EndedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EndedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverVehicleAssignments", x => x.Id);
                    table.CheckConstraint("CK_DriverVehicleAssignments_AssignedBy", "[AssignedByPartyType] IN ('USER', 'ORGANIZATION')");
                    table.CheckConstraint("CK_DriverVehicleAssignments_Period", "[EndDate] IS NULL OR [EndDate] >= [StartDate]");
                    table.ForeignKey(
                        name: "FK_DriverVehicleAssignments_Drivers_DriverId",
                        column: x => x.DriverId,
                        principalSchema: "drivers",
                        principalTable: "Drivers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DriverLicenses",
                schema: "drivers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DriverId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LicenseNumber = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    LicenseClassId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IssuedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ExpiresOn = table.Column<DateOnly>(type: "date", nullable: true),
                    IssuingAuthority = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VerifiedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RejectionReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SupersededAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverLicenses", x => x.Id);
                    table.CheckConstraint("CK_DriverLicenses_Dates", "[ExpiresOn] IS NULL OR [ExpiresOn] > [IssuedOn]");
                    table.ForeignKey(
                        name: "FK_DriverLicenses_DriverDocuments_DocumentId",
                        column: x => x.DocumentId,
                        principalSchema: "drivers",
                        principalTable: "DriverDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DriverLicenses_Drivers_DriverId",
                        column: x => x.DriverId,
                        principalSchema: "drivers",
                        principalTable: "Drivers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DriverLicenses_LicenseClasses_LicenseClassId",
                        column: x => x.LicenseClassId,
                        principalSchema: "drivers",
                        principalTable: "LicenseClasses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LicenseExpiryReminders",
                schema: "drivers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DriverId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LicenseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReminderType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    LicenseExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DueAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Status = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    SuppressionReason = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: true),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    LastAttemptAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DispatchedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LicenseExpiryReminders", x => x.Id);
                    table.CheckConstraint("CK_LicenseExpiryReminders_Attempts", "[AttemptCount] >= 0 AND [AttemptCount] <= 5");
                    table.ForeignKey(
                        name: "FK_LicenseExpiryReminders_DriverLicenses_LicenseId",
                        column: x => x.LicenseId,
                        principalSchema: "drivers",
                        principalTable: "DriverLicenses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LicenseExpiryReminders_Drivers_DriverId",
                        column: x => x.DriverId,
                        principalSchema: "drivers",
                        principalTable: "Drivers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "drivers",
                table: "LicenseClasses",
                columns: new[] { "Id", "AllowsSemiTrailer", "Code", "HasExpiry", "IsActive", "MaxTrailerGrossWeight", "MaxVehicleGrossWeight", "Name", "Regime", "SortOrder" },
                values: new object[,]
                {
                    { new Guid("01970000-0000-7000-8000-000000000501"), false, "B", true, true, 750m, 3500m, "B: cars up to 8 seats and trucks up to 3,500 kg; trailer up to 750 kg", "CURRENT", 10 },
                    { new Guid("01970000-0000-7000-8000-000000000502"), false, "C1", true, true, 750m, 7500m, "C1: trucks over 3,500 kg up to 7,500 kg (and class B); trailer up to 750 kg", "CURRENT", 20 },
                    { new Guid("01970000-0000-7000-8000-000000000503"), false, "C", true, true, 750m, null, "C: trucks over 7,500 kg (and classes B, C1); trailer up to 750 kg", "CURRENT", 30 },
                    { new Guid("01970000-0000-7000-8000-000000000504"), false, "D1", true, true, 750m, null, "D1: buses 9 to 16 seats (and classes B, C1, C); trailer up to 750 kg", "CURRENT", 40 },
                    { new Guid("01970000-0000-7000-8000-000000000505"), false, "D2", true, true, 750m, null, "D2: buses 17 to 29 seats (and classes B, C1, C, D1); trailer up to 750 kg", "CURRENT", 50 },
                    { new Guid("01970000-0000-7000-8000-000000000506"), false, "D", true, true, 750m, null, "D: buses over 29 seats (and classes B, C1, C, D1, D2); trailer up to 750 kg", "CURRENT", 60 },
                    { new Guid("01970000-0000-7000-8000-000000000507"), false, "BE", true, true, null, 3500m, "BE: class B vehicles with a trailer over 750 kg", "CURRENT", 70 },
                    { new Guid("01970000-0000-7000-8000-000000000508"), false, "C1E", true, true, null, 7500m, "C1E: class C1 vehicles with a trailer over 750 kg", "CURRENT", 80 },
                    { new Guid("01970000-0000-7000-8000-000000000509"), true, "CE", true, true, null, null, "CE: class C vehicles with a trailer over 750 kg; tractor units with a semi-trailer", "CURRENT", 90 },
                    { new Guid("01970000-0000-7000-8000-000000000510"), false, "D1E", true, true, null, null, "D1E: class D1 vehicles with a trailer over 750 kg", "CURRENT", 100 },
                    { new Guid("01970000-0000-7000-8000-000000000511"), false, "D2E", true, true, null, null, "D2E: class D2 vehicles with a trailer over 750 kg", "CURRENT", 110 },
                    { new Guid("01970000-0000-7000-8000-000000000512"), true, "DE", true, true, null, null, "DE: class D vehicles with a trailer over 750 kg; tractor units with a semi-trailer", "CURRENT", 120 },
                    { new Guid("01970000-0000-7000-8000-000000000521"), false, "LEGACY_B2", true, true, 750m, 3500m, "B2 (before 2025): cars and trucks under 3,500 kg, professional", "LEGACY", 210 },
                    { new Guid("01970000-0000-7000-8000-000000000522"), false, "LEGACY_C", true, true, 750m, null, "C (before 2025): trucks of 3,500 kg and over (and B2)", "LEGACY", 220 },
                    { new Guid("01970000-0000-7000-8000-000000000523"), false, "LEGACY_D", true, true, 750m, null, "D (before 2025): buses 10 to 30 seats (and B2, C)", "LEGACY", 230 },
                    { new Guid("01970000-0000-7000-8000-000000000524"), false, "LEGACY_E", true, true, 750m, null, "E (before 2025): buses over 30 seats (and B2, C, D)", "LEGACY", 240 },
                    { new Guid("01970000-0000-7000-8000-000000000525"), false, "LEGACY_FB2", true, true, null, 3500m, "FB2 (before 2025): B2 vehicles with a trailer", "LEGACY", 250 },
                    { new Guid("01970000-0000-7000-8000-000000000526"), true, "LEGACY_FC", true, true, null, null, "FC (before 2025): C vehicles with a trailer; tractor units with a semi-trailer", "LEGACY", 260 },
                    { new Guid("01970000-0000-7000-8000-000000000527"), false, "LEGACY_FD", true, true, null, null, "FD (before 2025): D vehicles with a trailer", "LEGACY", 270 },
                    { new Guid("01970000-0000-7000-8000-000000000528"), false, "LEGACY_FE", true, true, null, null, "FE (before 2025): E vehicles with a trailer", "LEGACY", 280 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_DriverAffiliations_OrganizationId_Status",
                schema: "drivers",
                table: "DriverAffiliations",
                columns: new[] { "OrganizationId", "Status" });

            migrationBuilder.CreateIndex(
                name: "UX_DriverAffiliations_DriverId_OrganizationId_Open",
                schema: "drivers",
                table: "DriverAffiliations",
                columns: new[] { "DriverId", "OrganizationId" },
                unique: true,
                filter: "[Status] <> 'TERMINATED'");

            migrationBuilder.CreateIndex(
                name: "IX_DriverAuditEntries_ActorUserId_OccurredAt",
                schema: "drivers",
                table: "DriverAuditEntries",
                columns: new[] { "ActorUserId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverAuditEntries_DriverId_OccurredAt",
                schema: "drivers",
                table: "DriverAuditEntries",
                columns: new[] { "DriverId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverDocuments_DriverId_DocumentType_Status",
                schema: "drivers",
                table: "DriverDocuments",
                columns: new[] { "DriverId", "DocumentType", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverDocuments_FileStorageKey",
                schema: "drivers",
                table: "DriverDocuments",
                column: "FileStorageKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DriverLicenses_DocumentId",
                schema: "drivers",
                table: "DriverLicenses",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_DriverLicenses_LicenseClassId",
                schema: "drivers",
                table: "DriverLicenses",
                column: "LicenseClassId");

            migrationBuilder.CreateIndex(
                name: "IX_DriverLicenses_LicenseNumber_Status",
                schema: "drivers",
                table: "DriverLicenses",
                columns: new[] { "LicenseNumber", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverLicenses_Status_SubmittedAt",
                schema: "drivers",
                table: "DriverLicenses",
                columns: new[] { "Status", "SubmittedAt" });

            migrationBuilder.CreateIndex(
                name: "UX_DriverLicenses_Driver_Number_Class_IssuedOn_OnRecord",
                schema: "drivers",
                table: "DriverLicenses",
                columns: new[] { "DriverId", "LicenseNumber", "LicenseClassId", "IssuedOn" },
                unique: true,
                filter: "[Status] IN ('DRAFT', 'PENDING_VERIFICATION', 'VERIFIED')");

            migrationBuilder.CreateIndex(
                name: "IX_Drivers_DriverCode",
                schema: "drivers",
                table: "Drivers",
                column: "DriverCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Drivers_UserId",
                schema: "drivers",
                table: "Drivers",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DriverVehicleAssignments_AssignedByPartyId_AssignedByPartyType_Status",
                schema: "drivers",
                table: "DriverVehicleAssignments",
                columns: new[] { "AssignedByPartyId", "AssignedByPartyType", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverVehicleAssignments_DriverId_Status",
                schema: "drivers",
                table: "DriverVehicleAssignments",
                columns: new[] { "DriverId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverVehicleAssignments_VehicleId_Status",
                schema: "drivers",
                table: "DriverVehicleAssignments",
                columns: new[] { "VehicleId", "Status" });

            migrationBuilder.CreateIndex(
                name: "UX_DriverVehicleAssignments_DriverId_OpenEnded",
                schema: "drivers",
                table: "DriverVehicleAssignments",
                column: "DriverId",
                unique: true,
                filter: "[Status] = 'ACTIVE' AND [EndDate] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_DriverVehicleAssignments_VehicleId_Primary_OpenEnded",
                schema: "drivers",
                table: "DriverVehicleAssignments",
                column: "VehicleId",
                unique: true,
                filter: "[Status] = 'ACTIVE' AND [AssignmentType] = 'PRIMARY' AND [EndDate] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LicenseClasses_Code",
                schema: "drivers",
                table: "LicenseClasses",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LicenseExpiryReminders_DriverId_Status",
                schema: "drivers",
                table: "LicenseExpiryReminders",
                columns: new[] { "DriverId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_LicenseExpiryReminders_LicenseId_ReminderType",
                schema: "drivers",
                table: "LicenseExpiryReminders",
                columns: new[] { "LicenseId", "ReminderType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LicenseExpiryReminders_Status_DueAt",
                schema: "drivers",
                table: "LicenseExpiryReminders",
                columns: new[] { "Status", "DueAt" },
                filter: "[Status] = 'PENDING'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConcurrencyLocks",
                schema: "drivers");

            migrationBuilder.DropTable(
                name: "DriverAffiliations",
                schema: "drivers");

            migrationBuilder.DropTable(
                name: "DriverAuditEntries",
                schema: "drivers");

            migrationBuilder.DropTable(
                name: "DriverVehicleAssignments",
                schema: "drivers");

            migrationBuilder.DropTable(
                name: "LicenseExpiryReminders",
                schema: "drivers");

            migrationBuilder.DropTable(
                name: "DriverLicenses",
                schema: "drivers");

            migrationBuilder.DropTable(
                name: "DriverDocuments",
                schema: "drivers");

            migrationBuilder.DropTable(
                name: "LicenseClasses",
                schema: "drivers");

            migrationBuilder.DropTable(
                name: "Drivers",
                schema: "drivers");
        }
    }
}
