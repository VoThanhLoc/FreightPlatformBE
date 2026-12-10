# Modules and cross-module integration

FreightPlatform is a modular monolith: there is one process, `Freight.Api`, and the business modules inside it have hard boundaries.
The rules are in [CLAUDE.md](../../CLAUDE.md#2-architecture); `tests/ArchitectureTests` enforces them.

## Implemented modules

| Module | Projects | Schema | Registration | Docs |
|---|---|---|---|---|
| Identity | `Identity.Domain`, `.Application`, `.Infrastructure`, `.Contracts` | `identity` | `AddIdentityModule` | [identity](../identity/README.md) |
| Organizations | `Organizations.Domain`, `.Application`, `.Infrastructure`, `.Contracts` | `organizations` | `AddOrganizationsModule` | [business/organizations](../business/organizations.md), [api/organizations](../api/organizations.md) |
| Vehicles | `Vehicles.Domain`, `.Application`, `.Infrastructure`, `.Contracts` | `vehicles` | `AddVehiclesModule` | [business/vehicles](../business/vehicles.md), [api/vehicles](../api/vehicles.md) |

## Dependency graph

```
Freight.Api ──► Identity.Application, Identity.Infrastructure
            ├─► Organizations.Application, Organizations.Infrastructure
            └─► Vehicles.Application, Vehicles.Infrastructure

Organizations.Infrastructure ──► Organizations.Application ──► Organizations.Domain ──► BuildingBlocks.Domain
                             ├─► Organizations.Contracts       │
                             └─► BuildingBlocks.Infrastructure  └─► BuildingBlocks.Application
                                                                └─► Identity.Contracts

Vehicles.Infrastructure ──► Vehicles.Application ──► Vehicles.Domain ──► BuildingBlocks.Domain
                        └─► BuildingBlocks.Infrastructure │
                                                          ├─► Vehicles.Contracts ──► BuildingBlocks.Contracts
                                                          ├─► BuildingBlocks.Application
                                                          ├─► Identity.Contracts
                                                          └─► Organizations.Contracts

Identity.Infrastructure      ──► Identity.Contracts        (implements IUserDirectory)
Organizations.Infrastructure ──► Organizations.Contracts   (implements IOrganizationDirectory)
Identity.Contracts, Organizations.Contracts ──► (nothing)
```

The module graph is acyclic: Vehicles depends on the Identity and Organizations contracts, Organizations on Identity's
contracts, and neither Identity nor Organizations knows anything about Vehicles.
## Identity → Organizations integration

| Need of Organizations | How it is met |
|---|---|
| The acting user | `ICurrentUser` (BuildingBlocks), populated from the validated access token by the host. Never taken from the request. |
| Referencing a user | A `UserId` (`Guid`) column, with no foreign key into `identity.Users`. |
| Recipient check when accepting an invitation; account active? | `Identity.Contracts.IUserDirectory.GetUserAsync`, which returns `UserIdentity`: normalized e-mail and phone, verification flags, active, full name. |
| Display names in member listings | `IUserDirectory.GetFullNamesAsync`, a batch call of at most 500 ids. |

`IUserDirectory` is read-only. It is implemented in Identity.Infrastructure with no-tracking projections, and registered by `AddIdentityModule`. It is the smallest addition that lets another module read account facts without reaching into Identity's internals. Identity's use cases, domain and migrations are unchanged.

Forbidden, and checked by tests:

- Organizations referencing `Identity.Domain`, `Identity.Application` or `Identity.Infrastructure`, which covers `IdentityDbContext` and Identity's repositories: `Cross_module_references_target_contracts_only`, `OrganizationsModuleTests`.
- `OrganizationsDbContext` mapping anything outside `Organizations.Domain`, or outside schema `organizations`: `OrganizationsModuleTests`.
- Foreign keys between schemas: the integration test `No_foreign_key_crosses_the_module_schema_and_no_global_role_is_added`.

## Business roles vs global roles

Identity's roles are global: currently only `PLATFORM_ADMIN`, plus `IDENTITY.*` permissions, checked with `[HasPermission]`. The business roles OWNER, ADMIN, MANAGER, DISPATCHER, ACCOUNTANT, DRIVER and MEMBER are **organization-scoped**: they are stored in `organizations.OrganizationRoles` and checked inside the Organizations use cases against the organization in the URL. A global role never grants organization access. Vehicles maps the same organization-scoped roles to its own `VEHICLES.*` permissions per vehicle; `PLATFORM_ADMIN` only unlocks the platform verification endpoints, never party access to vehicles.

## Identity and Organizations → Vehicles integration

| Need of Vehicles | How it is met |
|---|---|
| The acting user | `ICurrentUser`, never taken from the request. |
| The caller's organizations and roles there | `Organizations.Contracts.IOrganizationDirectory.ListActiveMembershipsAsync`, which returns active memberships with the organization's type, status and role codes. Vehicles maps role codes to its own `VEHICLES.*` permissions (`VehicleRolePolicy`). |
| Is a new owner or operator a real, active party? | `IUserDirectory.GetUserAsync` (active account) or `IOrganizationDirectory.GetOrganizationAsync` (status `ACTIVE`). |
| Referencing users and organizations | `OwnerUserId` / `OwnerOrganizationId` / `OperatorUserId` / `OperatorOrganizationId` / `…ByUserId` columns, with no foreign keys out of `vehicles`. |

`IOrganizationDirectory` (project `Organizations.Contracts`, BE-07) is read-only and additive. It is implemented in
Organizations.Infrastructure with no-tracking queries, and registered by `AddOrganizationsModule`. Organizations' use
cases, domain and migrations are unchanged. The contract's role and status codes are kept equal to the Organizations
domain by `VehiclesModuleTests.Organization_role_and_status_contracts_match_the_Organizations_domain`.

Vehicles publishes `Vehicles.Contracts`:

- `IVehicleEligibilityService`: for future Shipments and Transport. It does no caller authorization.
- `VehicleInspectionExpiringIntegrationEvent`: for a future Notifications module. Nothing publishes it yet; see
  [business/vehicles.md, section 6](../business/vehicles.md#6-inspection-expiry-reminders).

Forbidden, and checked by `VehiclesModuleTests`:

- Vehicles referencing or loading another module's Domain, Application or Infrastructure.
- Any constructor taking `IdentityDbContext` or `OrganizationsDbContext`.
- `VehiclesDbContext` mapping anything outside `Vehicles.Domain` or schema `vehicles`.
- An anonymous Vehicles endpoint.
- A role-restricted Vehicles controller other than platform verification (`PLATFORM_ADMIN`).
- A vehicle endpoint not scoped to `{vehicleId}`.

The integration test `The_migration_creates_only_the_vehicles_schema_with_its_own_history_and_seeded_master_data` checks
that no foreign key leaves the schema.
