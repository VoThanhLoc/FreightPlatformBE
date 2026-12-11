# FreightPlatform — Backend

Backend API for **FreightPlatform**, a freight transportation marketplace connecting shippers with carriers and drivers.

One backend API serves every client:

- **Flutter** mobile application
- **Angular** web portal
- **Angular** admin portal

## Technology stack

| Area | Choice |
|---|---|
| Runtime | .NET 10 |
| Language | C# (latest), nullable reference types enabled |
| API | ASP.NET Core Web API (controllers) + OpenAPI |
| Architecture | Clean Architecture, Modular Monolith |
| Database | SQL Server + Entity Framework Core 10 (one database, DbContext + schema per module), see [docs/database](docs/database/README.md) |
| Authentication | JWT bearer access tokens + rotating refresh tokens, BCrypt passwords, see [docs/identity](docs/identity/README.md) |
| Organizations | Organizations, memberships, organization-scoped roles and invitations, see [docs/business/organizations.md](docs/business/organizations.md) and [docs/architecture/modules.md](docs/architecture/modules.md) |
| Vehicles | Vehicles, ownership, operating agreements, documents, inspections, eligibility, see [docs/business/vehicles.md](docs/business/vehicles.md) and [docs/api/vehicles.md](docs/api/vehicles.md) |
| Drivers | Driver profiles, licences and verification, organization affiliations, vehicle assignments, documents, eligibility, see [docs/business/drivers.md](docs/business/drivers.md) and [docs/api/drivers.md](docs/api/drivers.md) |
| Package management | Central Package Management (`Directory.Packages.props`) |

## Solution structure

```
FreightPlatformBE/
├── src/
│   ├── Host/
│   │   └── Freight.Api/                    # ASP.NET Core host, composition root
│   │       ├── Controllers/
│   │       ├── Hubs/
│   │       ├── Middleware/
│   │       ├── Extensions/
│   │       ├── HealthChecks/
│   │       ├── Configuration/
│   │       └── Program.cs
│   ├── BuildingBlocks/
│   │   ├── BuildingBlocks.Domain/          # no project references
│   │   ├── BuildingBlocks.Application/     # -> Domain
│   │   ├── BuildingBlocks.Infrastructure/  # -> Application, Domain
│   │   └── BuildingBlocks.Contracts/       # no project references
│   └── Modules/
│       ├── Identity/                       # accounts, sign-in, sessions, global roles/permissions
│       │   ├── Identity.Domain/
│       │   ├── Identity.Application/
│       │   ├── Identity.Infrastructure/     # IdentityDbContext (schema identity), migrations, BCrypt, JWT
│       │   └── Identity.Contracts/          # public interfaces for other modules (IUserDirectory)
│       ├── Organizations/                  # organizations, members, org-scoped roles, invitations, documents, addresses
│       │   ├── Organizations.Domain/
│       │   ├── Organizations.Application/
│       │   ├── Organizations.Infrastructure/ # OrganizationsDbContext (schema organizations), migrations
│       │   └── Organizations.Contracts/     # public interfaces for other modules (IOrganizationDirectory)
│       ├── Vehicles/                       # vehicles, ownership, operating agreements, documents, inspections, eligibility
│       │   ├── Vehicles.Domain/
│       │   ├── Vehicles.Application/
│       │   ├── Vehicles.Infrastructure/    # VehiclesDbContext (schema vehicles), migrations
│       │   └── Vehicles.Contracts/         # IVehicleEligibilityService, IVehicleDirectory, inspection-expiring event
│       └── Drivers/                        # driver profiles, licences, affiliations, vehicle assignments, eligibility
│           ├── Drivers.Domain/
│           ├── Drivers.Application/
│           ├── Drivers.Infrastructure/     # DriversDbContext (schema drivers), migrations
│           └── Drivers.Contracts/          # IDriverEligibilityService, licence-expiring integration event
├── tests/
│   ├── UnitTests/
│   │   ├── BuildingBlocks.UnitTests/       # BuildingBlocks unit tests
│   │   ├── Freight.Api.UnitTests/          # API mapping and authorization unit tests
│   │   ├── Identity.UnitTests/             # Identity domain, use cases and security unit tests
│   │   ├── Organizations.UnitTests/        # Organizations domain, authorization matrix and use-case unit tests
│   │   ├── Vehicles.UnitTests/             # Vehicles domain, authorization and use-case unit tests
│   │   └── Drivers.UnitTests/              # Drivers domain, authorization and use-case unit tests
│   ├── IntegrationTests/
│   │   └── Freight.Api.IntegrationTests/   # in-memory API pipeline tests (WebApplicationFactory)
│   └── ArchitectureTests/
│       └── FreightPlatform.ArchitectureTests/ # dependency rules, discovered from src/**/*.csproj
├── docs/
│   ├── architecture/
│   ├── database/
│   ├── api/
│   ├── business/
│   └── identity/
├── FreightPlatform.sln
├── Directory.Build.props                   # shared build settings (net10.0, nullable, warnings as errors)
├── Directory.Packages.props                # central NuGet package versions
├── dotnet-tools.json                       # local tools (dotnet-ef 10.0.14)
├── .editorconfig
├── CLAUDE.md                               # architecture, conventions and rules for contributors / Claude
└── README.md
```

See [CLAUDE.md](CLAUDE.md) for architecture rules, dependency direction and coding conventions.

## Prerequisites

- .NET SDK 10.0.x (`dotnet --list-sdks`)
- Visual Studio 2026 (or VS Code / Rider), optional
- SQL Server (development: `.\SQLEXPRESS`, Windows authentication). See [docs/database/README.md](docs/database/README.md)

## Restore, build and run

```bash
dotnet tool restore
# once per machine: JWT signing key (user secret, never committed)
dotnet user-secrets set "Jwt:SigningKey" "<64 random bytes, base64>" --project src/Host/Freight.Api
# apply module migrations to the local database (never done at startup)
dotnet ef database update --project src/Modules/Identity/Identity.Infrastructure --startup-project src/Host/Freight.Api --context IdentityDbContext -- --environment Development
dotnet ef database update --project src/Modules/Organizations/Organizations.Infrastructure --startup-project src/Host/Freight.Api --context OrganizationsDbContext -- --environment Development
dotnet restore FreightPlatform.sln
dotnet build FreightPlatform.sln
dotnet test FreightPlatform.sln
dotnet run --project src/Host/Freight.Api
```

The API listens on `http://localhost:5252` (profile `http`) or `https://localhost:7157` (profile `https`).

Verify it is running:

```bash
curl http://localhost:5252/health          # liveness: Healthy
curl http://localhost:5252/health/ready    # readiness: Healthy when FreightPlatformDb is reachable, otherwise 503
curl http://localhost:5252/openapi/v1.json # OpenAPI document (Development environment only)
```

Alternatively, open `FreightPlatform.sln` in Visual Studio and run the `Freight.Api` project.

The development connection string is in `appsettings.Development.json`. Outside development, set the
`ConnectionStrings__FreightPlatformDb` environment variable; the API does not start without it. The same applies to
`Jwt__SigningKey` (see [docs/identity](docs/identity/README.md#5-jwt-configuration) for generating a key).

Real SQL Server tests are opt-in:

```powershell
$env:FREIGHTPLATFORM_TEST_SQLSERVER = 'Server=.\SQLEXPRESS;Trusted_Connection=True;TrustServerCertificate=True'
dotnet test FreightPlatform.sln
```
