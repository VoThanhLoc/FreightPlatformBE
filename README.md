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
| Database | SQL Server + Entity Framework Core *(planned)* |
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
│   │       ├── Configuration/
│   │       └── Program.cs
│   ├── BuildingBlocks/
│   │   ├── BuildingBlocks.Domain/          # no project references
│   │   ├── BuildingBlocks.Application/     # -> Domain
│   │   ├── BuildingBlocks.Infrastructure/  # -> Application, Domain
│   │   └── BuildingBlocks.Contracts/       # no project references
│   └── Modules/                            # business modules (to be added)
├── tests/
│   ├── UnitTests/
│   │   ├── BuildingBlocks.UnitTests/       # BuildingBlocks unit tests
│   │   └── Freight.Api.UnitTests/          # API mapping unit tests
│   ├── IntegrationTests/
│   │   └── Freight.Api.IntegrationTests/   # in-memory API pipeline tests (WebApplicationFactory)
│   └── ArchitectureTests/
│       └── FreightPlatform.ArchitectureTests/ # dependency rules, discovered from src/**/*.csproj
├── docs/
│   ├── architecture/
│   ├── database/
│   ├── api/
│   └── business/
├── FreightPlatform.sln
├── Directory.Build.props                   # shared build settings (net10.0, nullable, warnings as errors)
├── Directory.Packages.props                # central NuGet package versions
├── .editorconfig
├── CLAUDE.md                               # architecture, conventions and rules for contributors / Claude
└── README.md
```

See [CLAUDE.md](CLAUDE.md) for architecture rules, dependency direction and coding conventions.

## Prerequisites

- .NET SDK 10.0.x (`dotnet --list-sdks`)
- Visual Studio 2026 (or VS Code / Rider) — optional

## Restore, build and run

```bash
dotnet restore FreightPlatform.sln
dotnet build FreightPlatform.sln
dotnet test FreightPlatform.sln
dotnet run --project src/Host/Freight.Api
```

The API listens on `http://localhost:5252` (profile `http`) or `https://localhost:7157` (profile `https`).

Verify it is running:

```bash
curl http://localhost:5252/health          # Healthy
curl http://localhost:5252/openapi/v1.json # OpenAPI document (Development environment only)
```

Alternatively, open `FreightPlatform.sln` in Visual Studio and run the `Freight.Api` project.
