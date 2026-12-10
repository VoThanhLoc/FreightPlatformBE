using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Vehicles.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialVehicles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "vehicles");

            migrationBuilder.CreateTable(
                name: "VehicleAuditEntries",
                schema: "vehicles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    TargetResourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Details = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VehicleAuditEntries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "VehicleBodyTypes",
                schema: "vehicles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VehicleBodyTypes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "VehicleTypes",
                schema: "vehicles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    RequiresBodyType = table.Column<bool>(type: "bit", nullable: false),
                    SupportsTrailer = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VehicleTypes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Vehicles",
                schema: "vehicles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VehicleCode = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    LicensePlate = table.Column<string>(type: "varchar(12)", unicode: false, maxLength: 12, nullable: false),
                    VehicleTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VehicleBodyTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Manufacturer = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Model = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ManufactureYear = table.Column<int>(type: "int", nullable: true),
                    Color = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    DesignGrossWeight = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    PayloadCapacity = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    Length = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    Width = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    Height = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    Volume = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: true),
                    HasTrailer = table.Column<bool>(type: "bit", nullable: false),
                    TrailerType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: true),
                    TrailerGrossWeight = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    TransmissionType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: true),
                    SpecialVehicleType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: true),
                    Status = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    RegisteredByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Vehicles", x => x.Id);
                    table.CheckConstraint("CK_Vehicles_Dimensions", "[Length] > 0 AND [Width] > 0 AND [Height] > 0 AND ([Volume] IS NULL OR [Volume] > 0)");
                    table.CheckConstraint("CK_Vehicles_Trailer", "([HasTrailer] = 1 AND [TrailerType] IS NOT NULL AND [TrailerGrossWeight] > 0) OR ([HasTrailer] = 0 AND [TrailerType] IS NULL AND [TrailerGrossWeight] IS NULL)");
                    table.CheckConstraint("CK_Vehicles_Weights", "[DesignGrossWeight] > 0 AND [PayloadCapacity] > 0 AND [PayloadCapacity] <= [DesignGrossWeight]");
                    table.ForeignKey(
                        name: "FK_Vehicles_VehicleBodyTypes_VehicleBodyTypeId",
                        column: x => x.VehicleBodyTypeId,
                        principalSchema: "vehicles",
                        principalTable: "VehicleBodyTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Vehicles_VehicleTypes_VehicleTypeId",
                        column: x => x.VehicleTypeId,
                        principalSchema: "vehicles",
                        principalTable: "VehicleTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VehicleTypeBodyTypes",
                schema: "vehicles",
                columns: table => new
                {
                    VehicleTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VehicleBodyTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VehicleTypeBodyTypes", x => new { x.VehicleTypeId, x.VehicleBodyTypeId });
                    table.ForeignKey(
                        name: "FK_VehicleTypeBodyTypes_VehicleBodyTypes_VehicleBodyTypeId",
                        column: x => x.VehicleBodyTypeId,
                        principalSchema: "vehicles",
                        principalTable: "VehicleBodyTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VehicleTypeBodyTypes_VehicleTypes_VehicleTypeId",
                        column: x => x.VehicleTypeId,
                        principalSchema: "vehicles",
                        principalTable: "VehicleTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "VehicleDocuments",
                schema: "vehicles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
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
                    VerifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VerifiedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RejectionReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ArchivedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VehicleDocuments", x => x.Id);
                    table.CheckConstraint("CK_VehicleDocuments_Dates", "[ExpiresAt] IS NULL OR [IssuedAt] IS NULL OR [ExpiresAt] >= [IssuedAt]");
                    table.CheckConstraint("CK_VehicleDocuments_FileSize", "[FileSize] > 0");
                    table.ForeignKey(
                        name: "FK_VehicleDocuments_Vehicles_VehicleId",
                        column: x => x.VehicleId,
                        principalSchema: "vehicles",
                        principalTable: "Vehicles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VehicleInspections",
                schema: "vehicles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InspectionNumber = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    InspectionCenter = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    InspectedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ValidFrom = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Status = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VerificationStatus = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    RecordedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VerifiedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RejectionReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VehicleInspections", x => x.Id);
                    table.CheckConstraint("CK_VehicleInspections_Validity", "([Status] = 'PASSED' AND [ValidFrom] IS NOT NULL AND [ExpiresAt] > [ValidFrom]) OR ([Status] = 'FAILED' AND [ValidFrom] IS NULL AND [ExpiresAt] IS NULL)");
                    table.ForeignKey(
                        name: "FK_VehicleInspections_VehicleDocuments_DocumentId",
                        column: x => x.DocumentId,
                        principalSchema: "vehicles",
                        principalTable: "VehicleDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VehicleInspections_Vehicles_VehicleId",
                        column: x => x.VehicleId,
                        principalSchema: "vehicles",
                        principalTable: "Vehicles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VehicleOperatingAgreements",
                schema: "vehicles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OwnerOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OperatorType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    OperatorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OperatorOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AgreementType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    AgreementDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VerifiedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RejectionReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    TerminatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    TerminatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TerminationReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VehicleOperatingAgreements", x => x.Id);
                    table.CheckConstraint("CK_VehicleOperatingAgreements_Operator", "([OperatorType] = 'USER' AND [OperatorUserId] IS NOT NULL AND [OperatorOrganizationId] IS NULL) OR ([OperatorType] = 'ORGANIZATION' AND [OperatorOrganizationId] IS NOT NULL AND [OperatorUserId] IS NULL)");
                    table.CheckConstraint("CK_VehicleOperatingAgreements_Owner", "([OwnerType] = 'USER' AND [OwnerUserId] IS NOT NULL AND [OwnerOrganizationId] IS NULL) OR ([OwnerType] = 'ORGANIZATION' AND [OwnerOrganizationId] IS NOT NULL AND [OwnerUserId] IS NULL)");
                    table.CheckConstraint("CK_VehicleOperatingAgreements_Period", "[EndDate] IS NULL OR [EndDate] >= [StartDate]");
                    table.ForeignKey(
                        name: "FK_VehicleOperatingAgreements_VehicleDocuments_AgreementDocumentId",
                        column: x => x.AgreementDocumentId,
                        principalSchema: "vehicles",
                        principalTable: "VehicleDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VehicleOperatingAgreements_Vehicles_VehicleId",
                        column: x => x.VehicleId,
                        principalSchema: "vehicles",
                        principalTable: "Vehicles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VehicleOwnerships",
                schema: "vehicles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OwnerOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ClaimType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    OwnershipStartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    OwnershipEndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    SupportingDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RequestedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VerifiedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RejectionReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VehicleOwnerships", x => x.Id);
                    table.CheckConstraint("CK_VehicleOwnerships_Owner", "([OwnerType] = 'USER' AND [OwnerUserId] IS NOT NULL AND [OwnerOrganizationId] IS NULL) OR ([OwnerType] = 'ORGANIZATION' AND [OwnerOrganizationId] IS NOT NULL AND [OwnerUserId] IS NULL)");
                    table.CheckConstraint("CK_VehicleOwnerships_Period", "[OwnershipEndDate] IS NULL OR [OwnershipEndDate] >= [OwnershipStartDate]");
                    table.ForeignKey(
                        name: "FK_VehicleOwnerships_VehicleDocuments_SupportingDocumentId",
                        column: x => x.SupportingDocumentId,
                        principalSchema: "vehicles",
                        principalTable: "VehicleDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VehicleOwnerships_Vehicles_VehicleId",
                        column: x => x.VehicleId,
                        principalSchema: "vehicles",
                        principalTable: "Vehicles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InspectionExpiryReminders",
                schema: "vehicles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InspectionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReminderType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    InspectionExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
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
                    table.PrimaryKey("PK_InspectionExpiryReminders", x => x.Id);
                    table.CheckConstraint("CK_InspectionExpiryReminders_Attempts", "[AttemptCount] >= 0 AND [AttemptCount] <= 5");
                    table.ForeignKey(
                        name: "FK_InspectionExpiryReminders_VehicleInspections_InspectionId",
                        column: x => x.InspectionId,
                        principalSchema: "vehicles",
                        principalTable: "VehicleInspections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InspectionExpiryReminders_Vehicles_VehicleId",
                        column: x => x.VehicleId,
                        principalSchema: "vehicles",
                        principalTable: "Vehicles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "vehicles",
                table: "VehicleBodyTypes",
                columns: new[] { "Id", "Code", "IsActive", "Name", "SortOrder" },
                values: new object[,]
                {
                    { new Guid("01970000-0000-7000-8000-000000000201"), "CONTAINER", true, "Container carrier", 10 },
                    { new Guid("01970000-0000-7000-8000-000000000202"), "FLATBED", true, "Flatbed", 20 },
                    { new Guid("01970000-0000-7000-8000-000000000203"), "BOX", true, "Box", 30 },
                    { new Guid("01970000-0000-7000-8000-000000000204"), "REFRIGERATED", true, "Refrigerated", 40 },
                    { new Guid("01970000-0000-7000-8000-000000000205"), "TANKER", true, "Tanker", 50 },
                    { new Guid("01970000-0000-7000-8000-000000000206"), "DUMP", true, "Dump", 60 },
                    { new Guid("01970000-0000-7000-8000-000000000207"), "CURTAIN_SIDE", true, "Curtain side", 70 },
                    { new Guid("01970000-0000-7000-8000-000000000299"), "OTHER", true, "Other", 990 }
                });

            migrationBuilder.InsertData(
                schema: "vehicles",
                table: "VehicleTypes",
                columns: new[] { "Id", "Code", "IsActive", "Name", "RequiresBodyType", "SortOrder", "SupportsTrailer" },
                values: new object[,]
                {
                    { new Guid("01970000-0000-7000-8000-000000000101"), "TRUCK", true, "Truck", true, 10, true },
                    { new Guid("01970000-0000-7000-8000-000000000102"), "TRACTOR", true, "Tractor unit", false, 20, true },
                    { new Guid("01970000-0000-7000-8000-000000000103"), "TRAILER", true, "Trailer", true, 30, false },
                    { new Guid("01970000-0000-7000-8000-000000000104"), "VAN", true, "Van", true, 40, false },
                    { new Guid("01970000-0000-7000-8000-000000000105"), "PICKUP", true, "Pickup", true, 50, false },
                    { new Guid("01970000-0000-7000-8000-000000000199"), "OTHER", true, "Other", false, 990, true }
                });

            migrationBuilder.InsertData(
                schema: "vehicles",
                table: "VehicleTypeBodyTypes",
                columns: new[] { "VehicleBodyTypeId", "VehicleTypeId" },
                values: new object[,]
                {
                    { new Guid("01970000-0000-7000-8000-000000000202"), new Guid("01970000-0000-7000-8000-000000000101") },
                    { new Guid("01970000-0000-7000-8000-000000000203"), new Guid("01970000-0000-7000-8000-000000000101") },
                    { new Guid("01970000-0000-7000-8000-000000000204"), new Guid("01970000-0000-7000-8000-000000000101") },
                    { new Guid("01970000-0000-7000-8000-000000000205"), new Guid("01970000-0000-7000-8000-000000000101") },
                    { new Guid("01970000-0000-7000-8000-000000000206"), new Guid("01970000-0000-7000-8000-000000000101") },
                    { new Guid("01970000-0000-7000-8000-000000000207"), new Guid("01970000-0000-7000-8000-000000000101") },
                    { new Guid("01970000-0000-7000-8000-000000000299"), new Guid("01970000-0000-7000-8000-000000000101") },
                    { new Guid("01970000-0000-7000-8000-000000000201"), new Guid("01970000-0000-7000-8000-000000000103") },
                    { new Guid("01970000-0000-7000-8000-000000000202"), new Guid("01970000-0000-7000-8000-000000000103") },
                    { new Guid("01970000-0000-7000-8000-000000000203"), new Guid("01970000-0000-7000-8000-000000000103") },
                    { new Guid("01970000-0000-7000-8000-000000000204"), new Guid("01970000-0000-7000-8000-000000000103") },
                    { new Guid("01970000-0000-7000-8000-000000000205"), new Guid("01970000-0000-7000-8000-000000000103") },
                    { new Guid("01970000-0000-7000-8000-000000000206"), new Guid("01970000-0000-7000-8000-000000000103") },
                    { new Guid("01970000-0000-7000-8000-000000000207"), new Guid("01970000-0000-7000-8000-000000000103") },
                    { new Guid("01970000-0000-7000-8000-000000000299"), new Guid("01970000-0000-7000-8000-000000000103") },
                    { new Guid("01970000-0000-7000-8000-000000000203"), new Guid("01970000-0000-7000-8000-000000000104") },
                    { new Guid("01970000-0000-7000-8000-000000000204"), new Guid("01970000-0000-7000-8000-000000000104") },
                    { new Guid("01970000-0000-7000-8000-000000000299"), new Guid("01970000-0000-7000-8000-000000000104") },
                    { new Guid("01970000-0000-7000-8000-000000000202"), new Guid("01970000-0000-7000-8000-000000000105") },
                    { new Guid("01970000-0000-7000-8000-000000000203"), new Guid("01970000-0000-7000-8000-000000000105") },
                    { new Guid("01970000-0000-7000-8000-000000000299"), new Guid("01970000-0000-7000-8000-000000000105") },
                    { new Guid("01970000-0000-7000-8000-000000000201"), new Guid("01970000-0000-7000-8000-000000000199") },
                    { new Guid("01970000-0000-7000-8000-000000000202"), new Guid("01970000-0000-7000-8000-000000000199") },
                    { new Guid("01970000-0000-7000-8000-000000000203"), new Guid("01970000-0000-7000-8000-000000000199") },
                    { new Guid("01970000-0000-7000-8000-000000000204"), new Guid("01970000-0000-7000-8000-000000000199") },
                    { new Guid("01970000-0000-7000-8000-000000000205"), new Guid("01970000-0000-7000-8000-000000000199") },
                    { new Guid("01970000-0000-7000-8000-000000000206"), new Guid("01970000-0000-7000-8000-000000000199") },
                    { new Guid("01970000-0000-7000-8000-000000000207"), new Guid("01970000-0000-7000-8000-000000000199") },
                    { new Guid("01970000-0000-7000-8000-000000000299"), new Guid("01970000-0000-7000-8000-000000000199") }
                });

            migrationBuilder.CreateIndex(
                name: "IX_InspectionExpiryReminders_InspectionId_ReminderType",
                schema: "vehicles",
                table: "InspectionExpiryReminders",
                columns: new[] { "InspectionId", "ReminderType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InspectionExpiryReminders_Status_DueAt",
                schema: "vehicles",
                table: "InspectionExpiryReminders",
                columns: new[] { "Status", "DueAt" },
                filter: "[Status] = 'PENDING'");

            migrationBuilder.CreateIndex(
                name: "IX_InspectionExpiryReminders_VehicleId_Status",
                schema: "vehicles",
                table: "InspectionExpiryReminders",
                columns: new[] { "VehicleId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_VehicleAuditEntries_ActorUserId_OccurredAt",
                schema: "vehicles",
                table: "VehicleAuditEntries",
                columns: new[] { "ActorUserId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_VehicleAuditEntries_VehicleId_OccurredAt",
                schema: "vehicles",
                table: "VehicleAuditEntries",
                columns: new[] { "VehicleId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_VehicleBodyTypes_Code",
                schema: "vehicles",
                table: "VehicleBodyTypes",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VehicleDocuments_FileStorageKey",
                schema: "vehicles",
                table: "VehicleDocuments",
                column: "FileStorageKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VehicleDocuments_VehicleId_DocumentType_Status",
                schema: "vehicles",
                table: "VehicleDocuments",
                columns: new[] { "VehicleId", "DocumentType", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_VehicleInspections_DocumentId",
                schema: "vehicles",
                table: "VehicleInspections",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleInspections_VehicleId_VerificationStatus_InspectedAt",
                schema: "vehicles",
                table: "VehicleInspections",
                columns: new[] { "VehicleId", "VerificationStatus", "InspectedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_VehicleInspections_VerificationStatus_SubmittedAt",
                schema: "vehicles",
                table: "VehicleInspections",
                columns: new[] { "VerificationStatus", "SubmittedAt" });

            migrationBuilder.CreateIndex(
                name: "UX_VehicleInspections_VehicleId_InspectionNumber",
                schema: "vehicles",
                table: "VehicleInspections",
                columns: new[] { "VehicleId", "InspectionNumber" },
                unique: true,
                filter: "[VerificationStatus] <> 'REJECTED'");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleOperatingAgreements_AgreementDocumentId",
                schema: "vehicles",
                table: "VehicleOperatingAgreements",
                column: "AgreementDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleOperatingAgreements_OperatorOrganizationId_Status",
                schema: "vehicles",
                table: "VehicleOperatingAgreements",
                columns: new[] { "OperatorOrganizationId", "Status" },
                filter: "[OperatorOrganizationId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleOperatingAgreements_OperatorUserId_Status",
                schema: "vehicles",
                table: "VehicleOperatingAgreements",
                columns: new[] { "OperatorUserId", "Status" },
                filter: "[OperatorUserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleOperatingAgreements_OwnerOrganizationId_Status",
                schema: "vehicles",
                table: "VehicleOperatingAgreements",
                columns: new[] { "OwnerOrganizationId", "Status" },
                filter: "[OwnerOrganizationId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleOperatingAgreements_OwnerUserId_Status",
                schema: "vehicles",
                table: "VehicleOperatingAgreements",
                columns: new[] { "OwnerUserId", "Status" },
                filter: "[OwnerUserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleOperatingAgreements_Status_SubmittedAt",
                schema: "vehicles",
                table: "VehicleOperatingAgreements",
                columns: new[] { "Status", "SubmittedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_VehicleOperatingAgreements_VehicleId_Status",
                schema: "vehicles",
                table: "VehicleOperatingAgreements",
                columns: new[] { "VehicleId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_VehicleOwnerships_OwnerOrganizationId_Status",
                schema: "vehicles",
                table: "VehicleOwnerships",
                columns: new[] { "OwnerOrganizationId", "Status" },
                filter: "[OwnerOrganizationId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleOwnerships_OwnerUserId_Status",
                schema: "vehicles",
                table: "VehicleOwnerships",
                columns: new[] { "OwnerUserId", "Status" },
                filter: "[OwnerUserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleOwnerships_Status_CreatedAt",
                schema: "vehicles",
                table: "VehicleOwnerships",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_VehicleOwnerships_SupportingDocumentId",
                schema: "vehicles",
                table: "VehicleOwnerships",
                column: "SupportingDocumentId");

            migrationBuilder.CreateIndex(
                name: "UX_VehicleOwnerships_VehicleId_Pending",
                schema: "vehicles",
                table: "VehicleOwnerships",
                column: "VehicleId",
                unique: true,
                filter: "[Status] = 'PENDING_VERIFICATION'");

            migrationBuilder.CreateIndex(
                name: "UX_VehicleOwnerships_VehicleId_Verified",
                schema: "vehicles",
                table: "VehicleOwnerships",
                column: "VehicleId",
                unique: true,
                filter: "[Status] = 'VERIFIED'");

            migrationBuilder.CreateIndex(
                name: "IX_Vehicles_Status_VehicleTypeId",
                schema: "vehicles",
                table: "Vehicles",
                columns: new[] { "Status", "VehicleTypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_Vehicles_VehicleBodyTypeId",
                schema: "vehicles",
                table: "Vehicles",
                column: "VehicleBodyTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_Vehicles_VehicleCode",
                schema: "vehicles",
                table: "Vehicles",
                column: "VehicleCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vehicles_VehicleTypeId",
                schema: "vehicles",
                table: "Vehicles",
                column: "VehicleTypeId");

            migrationBuilder.CreateIndex(
                name: "UX_Vehicles_LicensePlate_InService",
                schema: "vehicles",
                table: "Vehicles",
                column: "LicensePlate",
                unique: true,
                filter: "[Status] <> 'DECOMMISSIONED'");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleTypeBodyTypes_VehicleBodyTypeId",
                schema: "vehicles",
                table: "VehicleTypeBodyTypes",
                column: "VehicleBodyTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_VehicleTypes_Code",
                schema: "vehicles",
                table: "VehicleTypes",
                column: "Code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InspectionExpiryReminders",
                schema: "vehicles");

            migrationBuilder.DropTable(
                name: "VehicleAuditEntries",
                schema: "vehicles");

            migrationBuilder.DropTable(
                name: "VehicleOperatingAgreements",
                schema: "vehicles");

            migrationBuilder.DropTable(
                name: "VehicleOwnerships",
                schema: "vehicles");

            migrationBuilder.DropTable(
                name: "VehicleTypeBodyTypes",
                schema: "vehicles");

            migrationBuilder.DropTable(
                name: "VehicleInspections",
                schema: "vehicles");

            migrationBuilder.DropTable(
                name: "VehicleDocuments",
                schema: "vehicles");

            migrationBuilder.DropTable(
                name: "Vehicles",
                schema: "vehicles");

            migrationBuilder.DropTable(
                name: "VehicleBodyTypes",
                schema: "vehicles");

            migrationBuilder.DropTable(
                name: "VehicleTypes",
                schema: "vehicles");
        }
    }
}
