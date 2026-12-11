# CLAUDE.md — FreightPlatform Backend

Guidance for Claude (and any engineer) working in this repository. Read it fully before making changes.

## 1. Project overview

**FreightPlatform** is a freight transportation marketplace. It connects shippers who need goods moved with carriers and drivers who move them: publishing loads, matching and bidding, booking, tracking shipments, and settling the commercial side of each job.

This repository (`FreightPlatformBE`) is the **single backend API** for all clients:

| Client | Technology | Audience |
|---|---|---|
| Mobile app | Flutter | Drivers, carriers, shippers on the move |
| Web portal | Angular | Shippers, carriers, dispatchers |
| Admin portal | Angular | Platform operators |

All clients consume the same HTTP API (and, later, the same real-time hubs). There is no client-specific backend.

### Technology stack

- .NET 10 / C# (latest language version)
- ASP.NET Core Web API, **controller-based** (not Minimal API)
- OpenAPI document generation (`Microsoft.AspNetCore.OpenApi`)
- SQL Server + Entity Framework Core 10 (one DbContext and schema per module)
- JWT bearer authentication (HS256), BCrypt password hashing, built-in rate limiting
- Central Package Management (`Directory.Packages.props`)

This is a production-oriented codebase, not a demo. Treat every change accordingly.

## 2. Architecture

### Modular Monolith

The system is deployed as **one process** (`Freight.Api`) but organized internally into **business modules** with hard boundaries. Each module owns its domain, use cases, persistence and public contracts. Microservices are explicitly **out of scope**; module boundaries are designed so a module *could* be extracted later, not so that it will be.

### Clean Architecture

Inside the shared BuildingBlocks (and, later, inside each module) code is layered:

```
Domain          Entities, value objects, domain events, invariants. No framework or infrastructure dependencies.
Application     Use cases, orchestration, ports (interfaces) the domain/application needs. Depends on Domain.
Infrastructure  Implementations of ports: persistence, messaging, external services. Depends on Application + Domain.
Contracts       Public, serializable types other modules/clients may depend on (integration events, DTOs). Independent.
Host (Api)      Composition root: DI wiring, HTTP pipeline, controllers, hubs, middleware.
```

### Solution layout

```
src/
  Host/Freight.Api/              Composition root and HTTP surface
    Controllers/  Hubs/  Middleware/  Extensions/  Configuration/
  BuildingBlocks/                Cross-cutting, business-agnostic foundations shared by modules
    BuildingBlocks.Domain/
    BuildingBlocks.Application/
    BuildingBlocks.Infrastructure/
    BuildingBlocks.Contracts/
  Modules/                       Business modules
    Identity/                    Identity.Domain / .Application / .Infrastructure / .Contracts (see docs/identity)
    Organizations/               Organizations.Domain / .Application / .Infrastructure / .Contracts (see docs/business/organizations.md)
    Vehicles/                    Vehicles.Domain / .Application / .Infrastructure / .Contracts (see docs/business/vehicles.md)
    Drivers/                     Drivers.Domain / .Application / .Infrastructure / .Contracts (see docs/business/drivers.md)
tests/
  UnitTests/  IntegrationTests/  ArchitectureTests/
docs/
  architecture/  database/  api/  business/  identity/
```

### Dependency direction (enforced)

```
BuildingBlocks.Domain          -> (nothing)
BuildingBlocks.Application     -> Domain
BuildingBlocks.Infrastructure  -> Application, Domain
BuildingBlocks.Contracts       -> (nothing)
Freight.Api                    -> Application, Infrastructure
```

Rules:

- Dependencies point **inward** toward Domain. Domain never references Application, Infrastructure, ASP.NET Core or EF Core.
- Contracts must not reference Domain or Infrastructure; it carries no behaviour.
- `Freight.Api` is the only composition root. Controllers stay thin: they translate HTTP to application calls and back.
- **No circular references.** **No cross-module references** to another module's Domain/Application/Infrastructure.
- Modules communicate only through **Contracts** (integration events / public interfaces), never by reaching into another module's internals or tables.
- BuildingBlocks contain only business-agnostic code. Freight-specific logic belongs in a module.

### Module boundaries

Each module lives under `src/Modules/<ModuleName>/` with its own Domain / Application / Infrastructure projects (plus Contracts once it publishes integration events), its own database schema, and its own DI registration extension called from `Program.cs`. A module must not read or write another module's tables. Do not create module folders or projects until the module is actually being implemented.

### Authentication and authorization

- Implemented by the Identity module ([docs/identity/README.md](docs/identity/README.md)); the API wires JWT bearer, a per-request session check, permission policies and rate limiting.
- **Secure by default:** every controller action requires an authenticated user. Mark public endpoints `[AllowAnonymous]` explicitly; new endpoint groups (e.g. hubs) must call `RequireAuthorization()`.
- Use `[HasPermission("MODULE.RESOURCE.ACTION")]` for permission checks, `[Authorize(Roles = ...)]` only for global roles. Global roles are platform-wide (`PLATFORM_ADMIN`); business roles (shipper, driver, dispatcher, ...) are organization-scoped and belong to the Organizations module.
- The current user comes from `ICurrentUser` (validated token), never from request input.
- Secrets (e.g. `Jwt:SigningKey`) come from user secrets or environment variables, never from `appsettings*.json`. Never log passwords, tokens or hashes.

### Persistence (SQL Server + EF Core 10)

- One database (`FreightPlatformDb`), **one DbContext per module**, one schema per module, migrations owned by the module. **Never create a central DbContext.**
- A module context derives from `ModuleDbContext` and is registered with `AddSqlServerModuleDbContext<TContext>(connectionString, "<schema>")`; its migrations history table is `<schema>.__EFMigrationsHistory`.
- No cross-module foreign keys, no mapping or querying of another module's tables; reference other aggregates by id.
- The connection string comes from configuration (`ConnectionStrings:FreightPlatformDb`), never from code or `appsettings.json`.
- Migrations are never applied on startup; production uses reviewed idempotent scripts or migration bundles.
- Details, commands and the health check behaviour: [docs/database/README.md](docs/database/README.md).

## 3. Coding conventions

### Naming

- Namespaces mirror folder/project names (`BuildingBlocks.Domain.…`, `Freight.Api.Middleware`). Use **file-scoped namespaces**.
- `PascalCase`: types, methods, properties, constants, public fields, events.
- `camelCase`: locals and parameters. `_camelCase`: private fields.
- Interfaces start with `I` (`IClock`). Async methods end with `Async`.
- One public type per file; file name equals type name.
- Controllers: plural resource nouns (`ShipmentsController`). Requests/responses: `…Request` / `…Response`.

### C#

- Follow `.editorconfig`; do not fight the formatter.
- Prefer `sealed` classes unless designed for inheritance. Prefer `record` for immutable data carriers.
- Keep members `private`/`internal` by default; expose only what other projects need.
- Use `var` when the type is apparent. Always use braces.
- No commented-out code, no unused usings, no `#region`.

### Nullable reference types

- Enabled solution-wide and **warnings are errors**. Do not suppress with `!` unless the invariant is proven and commented.
- Validate external input at the boundary; inside the domain, model optionality explicitly.

### Async/await

- Async all the way down for I/O. Never `.Result`, `.Wait()` or `GetAwaiter().GetResult()`.
- Accept and propagate `CancellationToken` on every async public method that does I/O (last parameter, named `cancellationToken`).
- No `async void` except event handlers. Do not use `ConfigureAwait(false)` in app code (ASP.NET Core has no sync context); libraries may decide case by case.

### Error handling

- Domain invariants are protected inside the domain; invalid state is unrepresentable or rejected at construction.
- Expected business failures (validation, not found, conflict) are modelled explicitly and mapped to HTTP status codes in one place, returning **RFC 7807 ProblemDetails**.
- Unexpected exceptions are handled by a single global middleware: logged once, returned as a generic 500 ProblemDetails, never leaking stack traces or internals.
- Do not catch exceptions you cannot handle meaningfully. Never swallow exceptions silently.
- Use structured logging (`ILogger<T>` with message templates), not string interpolation.
- Controllers return application results through `result.ToActionResult(this, <success response>)` (`Freight.Api.Extensions.ResultExtensions`). Never map `ErrorType` to status codes elsewhere; the single mapping is `ResultHttpMapper`.
- `Error.Message` and `DomainException.Message` are sent to clients: write them for end users and never include internal data.
- Full exception/result → HTTP mapping and the ProblemDetails format: [docs/api/error-handling.md](docs/api/error-handling.md).

### Dependency injection

- Constructor injection only; no service locator (`IServiceProvider` resolution in business code).
- Each project/module exposes one registration extension (e.g. `services.AddBuildingBlocksInfrastructure(configuration)`); `Program.cs` only calls these.
- Choose lifetimes deliberately: stateless services `Scoped` or `Singleton`; anything touching a DbContext is `Scoped`. Never capture a scoped service in a singleton.
- Bind configuration to strongly typed options (`IOptions<T>`) validated on start.

## 4. Development rules

1. **Inspect before modifying.** Read the existing code, configuration and docs before changing anything. Never overwrite a file you have not read.
2. **Do not change the agreed architecture** (layers, dependency direction, module boundaries, technology choices) without explicit approval.
3. **No unnecessary abstractions.** Add an interface, layer or pattern only when there is a concrete need now.
4. **Business logic lives in its owning module**, never in controllers, BuildingBlocks or another module.
5. **Packages:** add only what the task needs, via `Directory.Packages.props` (no `Version` on `PackageReference`). Do not guess versions; verify them.
6. **Build and test after every meaningful change** (`dotnet build FreightPlatform.sln`, `dotnet test`). The build must stay at 0 warnings / 0 errors.
7. **Never claim success without verification.** Report actual command output; distinguish done, partially done and not done.
8. Stay within the task's scope. Do not modify files outside the repository root.

## 5. Progress reporting

For every task, Claude must:

- **Before implementation:** report environment/code inspection findings and the implementation plan.
- **During implementation:** report at each major stage — completed tasks, current task, errors/blockers, and important architectural decisions.
- **At the end:** provide a final implementation report covering tasks completed, files created/modified, packages added, project references, build/test results, runtime verification, known issues, remaining work and the recommended next task — clearly separating completed, partially completed and unimplemented work.

## 6. Common commands

```bash
# once per machine: JWT signing key (secret, never committed) - see docs/identity/README.md
dotnet user-secrets set "Jwt:SigningKey" "<64 random bytes, base64>" --project src/Host/Freight.Api
dotnet tool restore
dotnet ef database update --project src/Modules/Identity/Identity.Infrastructure --startup-project src/Host/Freight.Api --context IdentityDbContext -- --environment Development
dotnet restore FreightPlatform.sln
dotnet build FreightPlatform.sln
dotnet test FreightPlatform.sln
dotnet run --project src/Host/Freight.Api          # http://localhost:5252
curl http://localhost:5252/health                  # -> Healthy
curl http://localhost:5252/openapi/v1.json         # Development only
```
