# Database & Persistence

FreightPlatform uses **one SQL Server database** (`FreightPlatformDb`) shared by all modules. Each business module owns
**its own DbContext, schema, entity configurations and migrations**. There is no central DbContext.

> Status (BE-08): four modules use the persistence foundation:
> - **Identity**: `IdentityDbContext`, schema `identity`, migration `InitialIdentity` (see [docs/identity](../identity/README.md)).
> - **Organizations**: `OrganizationsDbContext`, schema `organizations`, migration `InitialOrganizations` (see [section 11](#11-organizations-schema)).
> - **Vehicles**: `VehiclesDbContext`, schema `vehicles`, migration `InitialVehicles` (see [section 12](#12-vehicles-schema)).
> - **Drivers**: `DriversDbContext`, schema `drivers`, migration `InitialDrivers` (see [section 13](#13-drivers-schema)).
>
> Other modules follow the same design when they are added.

## 1. SQL Server environment (development)

| Item | Value |
|---|---|
| Instance | `.\SQLEXPRESS` (verified: `DESKTOP-EKBDNO3\SQLEXPRESS`) |
| Version | SQL Server **2019** Express, 15.0.2220.5 (verified with `SERVERPROPERTY('ProductVersion')`) |
| Authentication | Windows Authentication (no SQL logins, no passwords) |
| Database | `FreightPlatformDb` (**not created yet**, see below) |

EF Core 10 assumes SQL Server compatibility level **150 (SQL Server 2019)** by default, which matches the development
server. If production runs a different version, a module can set it via
`AddSqlServerModuleDbContext<T>(..., sqlServer => sqlServer.UseCompatibilityLevel(160))`.

Verify connectivity:

```powershell
sqlcmd -S .\SQLEXPRESS -E -C -Q "SELECT @@SERVERNAME, SERVERPROPERTY('ProductVersion')"
```

The database is created by the first module's `dotnet ef database update`. To create it empty beforehand (makes
`/health/ready` healthy):

```powershell
sqlcmd -S .\SQLEXPRESS -E -C -Q "IF DB_ID('FreightPlatformDb') IS NULL CREATE DATABASE [FreightPlatformDb]"
```

## 2. Connection string configuration

There is one connection string, named **`FreightPlatformDb`**. The API **fails at startup** if it is missing.

| Environment | Source |
|---|---|
| Development | `src/Host/Freight.Api/appsettings.Development.json`: `Server=.\SQLEXPRESS;Database=FreightPlatformDb;Trusted_Connection=True;TrustServerCertificate=True`. Windows auth, so it holds no secret and is committed. |
| Development, different local instance | User secrets (the `UserSecretsId` of Freight.Api is `freightplatform-api`), which override the file: `dotnet user-secrets set "ConnectionStrings:FreightPlatformDb" "<value>" --project src/Host/Freight.Api` |
| Test / Staging / Production | Environment variable `ConnectionStrings__FreightPlatformDb`, or a secret store (e.g. Azure Key Vault) added as a configuration provider. |

Rules:
- `appsettings.json` contains **no** connection string; C# code never contains one.
- Do not create SQL logins with passwords in committed files. Prefer Windows / Entra ID (managed identity) auth outside development.
- `TrustServerCertificate=True` is for the local self-signed certificate only. Production uses a trusted certificate (`Encrypt=True`, no `TrustServerCertificate`).

## 3. EF Core package strategy

Versions are managed centrally in `Directory.Packages.props`.

| Package | Version | Where | Status |
|---|---|---|---|
| `Microsoft.EntityFrameworkCore.SqlServer` | 10.0.14 | BuildingBlocks.Infrastructure | **Installed** (brings EF Core / Relational 10.0.14, `Microsoft.Data.SqlClient` 6.1.7) |
| `System.Security.Cryptography.Pkcs` | 10.0.14 | transitive pin | **Pinned**: SqlClient 6.1.7 depends on 9.0.11, affected by CVE-2026-84008 / CVE-2026-70162. Remove the pin when SqlClient depends on a patched version. |
| `Microsoft.EntityFrameworkCore.Design` | 10.0.14 | Freight.Api (startup project), `PrivateAssets=all` | Design-time only (`dotnet ef`); not shipped |
| `dotnet-ef` tool | 10.0.14 | local tool manifest `dotnet-tools.json` | **Installed**: run `dotnet tool restore` |
| `Microsoft.EntityFrameworkCore.Tools` | – | – | Not used (Visual Studio PMC only); use `dotnet ef` |

All EF Core packages must share one version. Upgrade them together with the .NET runtime patch.

## 4. Per-module DbContext ownership

Implemented in `BuildingBlocks.Infrastructure/Persistence`:

| Type | Purpose |
|---|---|
| `ModuleDbContext` (abstract) | Base class for a module's context. Applies the module schema as the model's default schema. Fails fast if the context was not configured with a module schema. |
| `AddSqlServerModuleDbContext<TContext>(connectionString, schema, configureSqlServer?)` | Registers one module context (scoped) for SQL Server, with schema and history table. |
| `SqlServerModuleOptions.Configure(...)` | The same configuration, reusable by an `IDesignTimeDbContextFactory` if a module ever needs one. |
| `ConnectionStrings.FreightPlatformDb` / `GetRequiredConnectionString` | Connection string name and fail-fast lookup. |

Module usage, as implemented by `Identity.Infrastructure`:

```csharp
public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : ModuleDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder); // applies HasDefaultSchema("identity")
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);
    }
}

// Identity.Infrastructure registration, called from Program.cs:
services.AddSqlServerModuleDbContext<IdentityDbContext>(connectionString, schema: "identity");
```

## 5. Per-module schema ownership

| Module | Schema | DbContext (Identity, Organizations, Vehicles and Drivers exist) |
|---|---|---|
| Identity | `identity` | `IdentityDbContext` (implemented, BE-05) |
| Organizations | `organizations` | `OrganizationsDbContext` (implemented, BE-06) |
| Vehicles | `vehicles` | `VehiclesDbContext` (implemented, BE-07) |
| Drivers | `drivers` | `DriversDbContext` (implemented, BE-08) |
| Shipments | `shipments` | `ShipmentsDbContext` |
| Quotations | `quotations` | `QuotationsDbContext` |
| Contracts | `contracts` | `ContractsDbContext` |
| Transport | `transport` | `TransportDbContext` |
| Tracking | `tracking` | `TrackingDbContext` |
| Payments | `payments` | `PaymentsDbContext` |
| Notifications | `notifications` | `NotificationsDbContext` |
| Administration | `administration` | `AdministrationDbContext` |

Schema names are validated: lowercase letters, digits and `_`, starting with a letter. `dbo` is rejected.

## 6. Per-module migration history

Each module has its own history table, **`[<schema>].[__EFMigrationsHistory]`**, for example `identity.__EFMigrationsHistory`.
Modules are therefore migrated, versioned and rolled back independently. Migrations live in the module's Infrastructure
assembly (the DbContext's assembly), under `Persistence/Migrations`.

## 7. Development migration commands

Run from the repository root. Freight.Api is the startup project, so its configuration supplies the connection string.
`-- --environment Development` makes `appsettings.Development.json` and user secrets apply.

```powershell
dotnet tool restore

# Create a migration for one module
dotnet ef migrations add InitialCreate `
  --project src/Modules/Identity/Identity.Infrastructure `
  --startup-project src/Host/Freight.Api `
  --context IdentityDbContext `
  --output-dir Persistence/Migrations `
  -- --environment Development

# Apply it to the local database
dotnet ef database update --project src/Modules/Identity/Identity.Infrastructure --startup-project src/Host/Freight.Api --context IdentityDbContext -- --environment Development
dotnet ef database update --project src/Modules/Organizations/Organizations.Infrastructure --startup-project src/Host/Freight.Api --context OrganizationsDbContext -- --environment Development
dotnet ef database update --project src/Modules/Vehicles/Vehicles.Infrastructure --startup-project src/Host/Freight.Api --context VehiclesDbContext -- --environment Development
dotnet ef database update --project src/Modules/Drivers/Drivers.Infrastructure --startup-project src/Host/Freight.Api --context DriversDbContext -- --environment Development

# List / remove the last unapplied migration
dotnet ef migrations list   --project src/Modules/Identity/Identity.Infrastructure --startup-project src/Host/Freight.Api --context IdentityDbContext -- --environment Development
dotnet ef migrations remove --project src/Modules/Identity/Identity.Infrastructure --startup-project src/Host/Freight.Api --context IdentityDbContext -- --environment Development
```

Always pass `--context`: with several modules there are several contexts.

## 8. Production migration strategy

- **Migrations never run on application startup.** The API does not call `Database.Migrate()`.
- CI/CD generates artefacts per module, and they are reviewed before deployment:
  - Idempotent SQL script (preferred for review/DBA approval):
    `dotnet ef migrations script --idempotent --project <module>.Infrastructure --startup-project src/Host/Freight.Api --context <Module>DbContext --output artifacts/sql/<module>.sql`
  - Or a migration bundle:
    `dotnet ef migrations bundle --project <module>.Infrastructure --startup-project src/Host/Freight.Api --context <Module>DbContext --self-contained -r linux-x64 --output artifacts/efbundle-<module>`
    and run it with `--connection "<from secret store>"`.
- Deploy order: database changes first (backward-compatible, expand/contract), then the application.
- The deployment identity used for migrations needs DDL rights on the module schema. The application identity needs only DML rights.

## 9. Database health check behaviour

| Endpoint | Meaning | Checks | Status |
|---|---|---|---|
| `GET /health` | **Liveness**: the process is up | none; never touches the database | 200 `Healthy` |
| `GET /health/ready` | **Readiness**: dependencies reachable | `sqlserver`: opens a real connection and runs `SELECT 1` (5 s timeout) | 200 `Healthy` / 503 `Unhealthy` |

- The check uses `Microsoft.Data.SqlClient` directly (no health-check packages and no DbContext needed).
- The probe connection disables SqlClient's login retry (`ConnectRetryCount=0`), uses a 4 s connect timeout and
  `PoolBlockingPeriod=NeverBlock`. Without these, a missing or offline database (error 4060, which SqlClient treats as
  transient) made the probe wait for a 10 s retry and hit the 5 s check timeout. Measured against SQLEXPRESS: 5,020 ms
  before the change, 36 ms after. The application's own connections are unaffected.
- Responses contain only the status word. Exception details are logged, never returned.
- With the development configuration, `/health/ready` returns **503 until `FreightPlatformDb` exists** (see section 1).

## 10. Rules preventing cross-module database coupling

1. One DbContext per module, in that module's `.Infrastructure` project. **No central DbContext.** BuildingBlocks contains only the abstract `ModuleDbContext`.
2. A module maps **only its own tables in its own schema**. It never maps, queries or joins another module's tables.
3. **No cross-module foreign keys.** Reference other modules' aggregates by id (a `Guid` value) only.
4. Another module's DbContext, repositories and Infrastructure are never referenced. Data from other modules comes through their **Contracts** (integration events or public query interfaces).
5. Domain, Application and Contracts never reference EF Core or SqlClient.
6. No migration creates or alters objects outside its module's schema.

Enforced automatically by `tests/ArchitectureTests`:

| Rule | Test |
|---|---|
| Cross-module references only to Contracts (covers rule 4) | `Cross_module_references_target_contracts_only` |
| No EF Core / SqlClient in Domain, Application or Contracts (rule 5) | `Domain_Application_and_Contracts_do_not_depend_on_EF_Core_or_SqlClient` |
| Concrete DbContexts only in module Infrastructure, at most one per module (rule 1) | `Solution_has_no_central_or_misplaced_DbContext` |

Rules 2, 3 and 6 are enforced by code review of entity configurations and migration scripts.

## Tests

| Kind | Where | Needs SQL Server |
|---|---|---|
| Registration (provider, connection string, schema, history table, DI lifetime), checked through EF-generated SQL | `tests/UnitTests/BuildingBlocks.UnitTests/Infrastructure/Persistence` | No |
| Liveness/readiness with an unreachable database, fail-fast on missing connection string | `tests/IntegrationTests/.../HealthCheckTests.cs` | No |
| Readiness against a real database; module tables and history table in the module schema | `tests/IntegrationTests/.../SqlServer` | **Yes, opt-in** |

The real SQL Server tests create a temporary `FreightPlatformTest_<guid>` database and drop it afterwards. Run them with:

```powershell
$env:FREIGHTPLATFORM_TEST_SQLSERVER = 'Server=.\SQLEXPRESS;Trusted_Connection=True;TrustServerCertificate=True'
dotnet test
```

## 11. Organizations schema

`OrganizationsDbContext` (`src/Modules/Organizations/Organizations.Infrastructure`), migration `20261210133211_InitialOrganizations`, history table `organizations.__EFMigrationsHistory`. Business rules: [docs/business/organizations.md](../business/organizations.md).

- Enums are stored as `varchar(40)` UPPER_SNAKE codes (`TRANSPORT_COMPANY`, `REMOVED`, ...), never as numbers.
- Timestamps are `datetimeoffset` values from `IDateTimeProvider` (UTC).
- Ids are `Guid.CreateVersion7()` values.

| Table | Purpose | Keys and constraints |
|---|---|---|
| `Organizations` | Organization profile | PK `Id`; **unique** `OrganizationCode`; filtered index `TaxCode` (not unique); `RowVersion` (aggregate concurrency token) |
| `OrganizationRoles` | 7 system roles per organization | FK → Organizations; **unique** `(OrganizationId, Code)` and `(OrganizationId, Name)` |
| `OrganizationMembers` | Memberships, including history | FK → Organizations; **unique filtered** `UX_OrganizationMembers_OrganizationId_UserId_Current` `(OrganizationId, UserId) WHERE Status <> 'REMOVED'`; index `(UserId, Status)` ("my organizations"); index `(OrganizationId, Status, JoinedAt)` (member listing) |
| `OrganizationMemberRoles` | Member ↔ role | PK `(OrganizationMemberId, OrganizationRoleId)`; FK → members (cascade), FK → roles (restrict) |
| `OrganizationInvitations` | Invitations | FK → Organizations; **unique** `TokenHash` (`binary(32)`, SHA-256); **unique filtered** `UX_OrganizationInvitations_Recipient_Pending` `(OrganizationId, RecipientType, RecipientIdentifier) WHERE Status = 'PENDING'`; index `(OrganizationId, Status, CreatedAt)`; `RowVersion` |
| `OrganizationInvitationRoles` | Roles to grant on acceptance | PK `(OrganizationInvitationId, OrganizationRoleId)`; FK → invitations (cascade), FK → roles (restrict) |
| `OrganizationDocuments` | Document metadata | FK → Organizations; **unique** `FileStorageKey`; index `(OrganizationId, Status, CreatedAt)`; `RowVersion` |
| `OrganizationAddresses` | Addresses | FK → Organizations; **unique filtered** `UX_OrganizationAddresses_OrganizationId_Registered` `(OrganizationId) WHERE AddressType = 'REGISTERED'`; index `(OrganizationId, AddressType)`; `decimal(9,6)` coordinates; `RowVersion` |
| `OrganizationAuditLog` | Append-only audit trail | FK → Organizations; index `(OrganizationId, OccurredAt)` |

**No foreign key leaves the schema.**
- `UserId`, `CreatedByUserId`, `InvitedByUserId`, `AssignedByUserId`, `UploadedByUserId`, `ActorUserId` and the other user columns reference `identity.Users` by value only.
- Every FK that does exist is internal to `organizations`, and none uses cascade delete from `Organizations`: organizations are never hard-deleted.
- Default roles are created by the application, inside the transaction that creates the organization (`Organization.Create`, idempotent `EnsureDefaultRoles`). Nothing is seeded by migration, because roles belong to each organization.

**Concurrency and transactions.**
- Each use case commits with a single `SaveChanges`, which is one transaction. That covers creating an organization with its roles and owner, accepting an invitation together with the new membership, and transferring ownership.
- `OrganizationsUnitOfWork` marks the `Organizations` row as modified whenever a member, member role or role of that organization changes. Its `RowVersion` therefore turns concurrent membership and role changes into a `409 Organization.ConcurrentModification`. This is how the last-OWNER and transfer invariants survive concurrent requests.
- The filtered unique indexes back the rules on duplicate memberships, pending invitations and registered addresses. Violations surface as `UniqueConstraintViolation`, which becomes a 409.

**Application status.** The migration is part of the repository but has **not** been applied to the development `FreightPlatformDb`. A reviewed idempotent script can be generated with `dotnet ef migrations script --idempotent --project src/Modules/Organizations/Organizations.Infrastructure --startup-project src/Host/Freight.Api --context OrganizationsDbContext --output artifacts/sql/organizations-InitialOrganizations.sql` (`artifacts/` is git-ignored). The script only creates schema `organizations`, its history table, 9 tables and 17 indexes; it reads and alters nothing in `identity`. Run scripts with `QUOTED_IDENTIFIER ON` (for example `sqlcmd -I -i <script>`): SQL Server refuses to create the filtered unique indexes otherwise. This also applies to the Identity script. SSMS and `dotnet ef database update` set it by default. A rehearsal on a copy of the BE-05 schema with data (applied twice) left every `identity` object, column, index, row and history entry unchanged. Apply it with the `database update` command in section 7, or with a reviewed idempotent script (section 8). The opt-in SQL Server integration tests apply it to temporary databases.

## 12. Vehicles schema

`VehiclesDbContext` (`src/Modules/Vehicles/Vehicles.Infrastructure`), migration `20261210163931_InitialVehicles`, history
table `vehicles.__EFMigrationsHistory`. Business rules: [docs/business/vehicles.md](../business/vehicles.md).

| Table | Purpose | Keys, constraints and indexes |
|---|---|---|
| `VehicleTypes` | Configurable vehicle types (6 seeded) | PK `Id`; **unique** `Code` |
| `VehicleBodyTypes` | Configurable body types (8 seeded) | PK `Id`; **unique** `Code` |
| `VehicleTypeBodyTypes` | Type ↔ body compatibility (29 seeded pairs) | PK `(VehicleTypeId, VehicleBodyTypeId)`; FKs to both (cascade from the type only) |
| `Vehicles` | Vehicle and specification | **unique** `VehicleCode`; **unique filtered** `UX_Vehicles_LicensePlate_InService` `(LicensePlate) WHERE Status <> 'DECOMMISSIONED'`; index `(Status, VehicleTypeId)`; FKs → types; `decimal(12,2)` weights, `decimal(6,2)` dimensions, `decimal(9,2)` volume; checks `CK_Vehicles_Weights` (payload ≤ gross), `CK_Vehicles_Dimensions`, `CK_Vehicles_Trailer`; `RowVersion` (aggregate concurrency token) |
| `VehicleOwnerships` | Ownership claims and history | FK → Vehicles, → VehicleDocuments (supporting document); **unique filtered** `UX_VehicleOwnerships_VehicleId_Pending` `WHERE Status = 'PENDING_VERIFICATION'` and `UX_VehicleOwnerships_VehicleId_Verified` `WHERE Status = 'VERIFIED'`; filtered indexes `(OwnerUserId, Status)`, `(OwnerOrganizationId, Status)`; index `(Status, CreatedAt)` (queue); checks `CK_VehicleOwnerships_Owner` (exactly one owner id matching `OwnerType`), `CK_VehicleOwnerships_Period` |
| `VehicleOperatingAgreements` | Operating agreements and history | FK → Vehicles, → VehicleDocuments; indexes `(VehicleId, Status)`, `(Status, SubmittedAt)`, filtered `(OwnerUserId\|OwnerOrganizationId\|OperatorUserId\|OperatorOrganizationId, Status)`; checks `CK_…_Owner`, `CK_…_Operator`, `CK_…_Period`; `RowVersion` |
| `VehicleInspections` | Inspection history | FK → Vehicles, → VehicleDocuments; **unique filtered** `UX_VehicleInspections_VehicleId_InspectionNumber` `WHERE VerificationStatus <> 'REJECTED'`; indexes `(VehicleId, VerificationStatus, InspectedAt)`, `(VerificationStatus, SubmittedAt)`; check `CK_VehicleInspections_Validity` (passed ⇒ `ExpiresAt > ValidFrom`; failed ⇒ no validity) |
| `VehicleDocuments` | Document metadata | FK → Vehicles; **unique** `FileStorageKey`; index `(VehicleId, DocumentType, Status)`; checks `FileSize > 0`, dates; `RowVersion` |
| `InspectionExpiryReminders` | Scheduled reminders (outbox-like, not yet dispatched) | FK → Vehicles, → VehicleInspections; **unique** `(InspectionId, ReminderType)` (idempotency); filtered index `(Status, DueAt) WHERE Status = 'PENDING'`; check on `AttemptCount`; `RowVersion` |
| `VehicleAuditEntries` | Append-only audit trail | indexes `(VehicleId, OccurredAt)`, `(ActorUserId, OccurredAt)` |

In total: 10 tables, 32 indexes (9 unique), 13 foreign keys and 12 check constraints, all inside `vehicles`.

- **No cross-module keys.** User and organization ids are plain `uniqueidentifier` columns; no foreign key leaves `vehicles`.
  Enum values are stored as their UPPER_SNAKE codes (`varchar(40)`).
- **History.** Restrict-only foreign keys: vehicles and their history are never hard-deleted.
- **Transactions.** Each use case commits with one `SaveChanges`, which is one transaction. That covers registering a
  vehicle with its claim and audit entries; verifying a transfer, which ends the previous ownership; and approving an
  inspection, which suppresses obsolete reminders and schedules the new one.
- **Concurrency.** `VehiclesUnitOfWork` marks the `Vehicles` row modified whenever an ownership, agreement or inspection of
  that vehicle changes. Its `RowVersion` turns a decision made on a stale aggregate into
  `409 Vehicle.ConcurrentModification`, and the losing request writes nothing. For example, two conflicting agreements
  verified at once, or a child record added after another change (integration tests).
- **Logging.** EF Core's "save failed" log entry is disabled for this context, so duplicate-key messages quoting a licence
  plate do not reach the logs. Unique and concurrency violations are expected 409 outcomes.

**Application status.**

- **Not applied.** The migration is part of the repository but has **not** been applied to the development
  `FreightPlatformDb`.
- **Review script.** Generate it with `dotnet ef migrations script --idempotent --project src/Modules/Vehicles/Vehicles.Infrastructure --startup-project src/Host/Freight.Api --context VehiclesDbContext --output artifacts/sql/vehicles-InitialVehicles.sql`.
  It only creates schema `vehicles`, its history table, the 10 tables with their indexes and constraints, and the master
  data seed. It reads and alters nothing in `identity` or `organizations`, and contains no `DROP`.
- **Rehearsal.** The script was run twice on an empty scratch database with `sqlcmd -I`. The second run was a no-op:
  one history row, 6 types, 8 bodies and 29 pairs.
- **Applying it.** Run it with `QUOTED_IDENTIFIER ON` (`sqlcmd -I`) because of the filtered indexes, or use the
  `database update` command in section 7.
- **Tests.** The opt-in SQL Server integration tests apply it to temporary databases.

## 13. Drivers schema

`DriversDbContext` (`src/Modules/Drivers/Drivers.Infrastructure`), migration `20261211012338_InitialDrivers`, history
table `drivers.__EFMigrationsHistory`. Business rules: [docs/business/drivers.md](../business/drivers.md).

| Table | Purpose | Keys, constraints and indexes |
|---|---|---|
| `LicenseClasses` | Licence classes (20 seeded, fixed ids) | PK `Id`; **unique** `Code`; `decimal(12,2)` weight limits |
| `Drivers` | Driver profiles | **unique** `UserId` (one profile per account); **unique** `DriverCode`; check `CK_Drivers_ProfessionalSinceYear`; `RowVersion` (aggregate concurrency token) |
| `DriverLicenses` | Licence records and history | FK → Drivers, → LicenseClasses, → DriverDocuments; **unique filtered** `UX_DriverLicenses_Driver_Number_Class_IssuedOn_OnRecord` on `(DriverId, LicenseNumber, LicenseClassId, IssuedOn)` `WHERE Status IN ('DRAFT','PENDING_VERIFICATION','VERIFIED')` (per driver: other drivers' drafts never collide); indexes `(LicenseNumber, Status)`, `(Status, SubmittedAt)` (queue); check `CK_DriverLicenses_Dates` (`ExpiresOn > IssuedOn`) |
| `DriverAffiliations` | Affiliations and history | FK → Drivers; **unique filtered** `UX_DriverAffiliations_DriverId_OrganizationId_Open` `WHERE Status <> 'TERMINATED'`; index `(OrganizationId, Status)`; check `CK_DriverAffiliations_Period` |
| `DriverVehicleAssignments` | Assignments and history | FK → Drivers; **unique filtered** `UX_DriverVehicleAssignments_DriverId_OpenEnded` `WHERE Status = 'ACTIVE' AND EndDate IS NULL` and `UX_DriverVehicleAssignments_VehicleId_Primary_OpenEnded` `WHERE Status = 'ACTIVE' AND AssignmentType = 'PRIMARY' AND EndDate IS NULL`; indexes `(DriverId, Status)`, `(VehicleId, Status)`, `(AssignedByPartyId, AssignedByPartyType, Status)`; checks `CK_…_Period`, `CK_…_AssignedBy`; `RowVersion` |
| `ConcurrencyLocks` | Lock rows per driver, vehicle and licence number (scope `DRIVER`, `VEHICLE`, `LICENSE_NUMBER`; for a number, `ScopeId` is a SHA-256-derived id, not the number) | PK `(Scope, ScopeId)`; `RowVersion` |
| `DriverDocuments` | Document metadata | FK → Drivers; **unique** `FileStorageKey`; index `(DriverId, DocumentType, Status)`; checks `FileSize > 0`, dates; `RowVersion` |
| `LicenseExpiryReminders` | Scheduled reminders (outbox-like, not yet dispatched) | FK → Drivers, → DriverLicenses; **unique** `(LicenseId, ReminderType)` (idempotency); filtered index `(Status, DueAt) WHERE Status = 'PENDING'`; check on `AttemptCount`; `RowVersion` |
| `DriverAuditEntries` | Append-only audit trail (no licence numbers) | indexes `(DriverId, OccurredAt)`, `(ActorUserId, OccurredAt)` |

In total: 9 tables plus the history table, 22 indexes (9 unique, of which 4 filtered; plus 1 filtered non-unique), 8
foreign keys and 8 check constraints, all inside `drivers`.

- **No cross-module keys.** User, organization and vehicle ids are plain `uniqueidentifier` columns. Enum values are
  stored as UPPER_SNAKE codes (`varchar(40)`). Restrict-only foreign keys: nothing is hard-deleted.
- **No cross-driver licence-number index.** A number belongs to one driver once pending or verified, but one driver
  legitimately has several records with the same number (classes, renewals), so no unique index can express it. Submit
  and verify check it under the `LICENSE_NUMBER` lock row instead (integration tests race both).
- **No "one verified record per class" index.** That rule is enforced by the driver aggregate under its row version: EF
  Core does not order the two updates of a renewal (new record verified, old one superseded) inside a batch, so a
  filtered unique index could reject a valid renewal.
- **Transactions and concurrency.** One `SaveChanges` per use case. `DriversUnitOfWork` bumps `Drivers.RowVersion`
  whenever a licence record or affiliation changes; assignment changes, the use cases that end assignments, and licence
  submission/verification read and touch `ConcurrencyLocks` rows before reading what they decide on. Stale decisions and
  races become `409 Driver.ConcurrentModification` and write nothing (integration tests race profile creation,
  assignments, assignment creation against termination/deactivation/suspension, and licence submission/verification).
- **Logging.** EF Core's "save failed" log entry is disabled for this context: SQL Server's duplicate-key message would
  quote a licence number.

**Application status.**

- **Not applied.** The migration is part of the repository but has **not** been applied to the development
  `FreightPlatformDb`.
- **Review script.** `dotnet ef migrations script --idempotent --project src/Modules/Drivers/Drivers.Infrastructure --startup-project src/Host/Freight.Api --context DriversDbContext --output artifacts/sql/drivers-InitialDrivers.sql`
  (`artifacts/` is git-ignored). It only creates schema `drivers`, its history table, the 9 tables with their indexes and
  constraints, and the licence-class seed. It reads and alters nothing in other schemas and contains no `DROP`.
- **Applying it.** Run the script with `QUOTED_IDENTIFIER ON` (`sqlcmd -I`) because of the filtered indexes, or use the
  `database update` command in section 7. Apply Drivers after Vehicles (no database dependency, but the API needs both).
- **Tests.** The opt-in SQL Server integration tests apply it to temporary databases.
