# Modules and cross-module integration

FreightPlatform is a modular monolith: there is one process, `Freight.Api`, and the business modules inside it have hard boundaries.
The rules are in [CLAUDE.md](../../CLAUDE.md#2-architecture); `tests/ArchitectureTests` enforces them.

## Implemented modules

| Module | Projects | Schema | Registration | Docs |
|---|---|---|---|---|
| Identity | `Identity.Domain`, `.Application`, `.Infrastructure`, `.Contracts` | `identity` | `AddIdentityModule` | [identity](../identity/README.md) |
| Organizations | `Organizations.Domain`, `.Application`, `.Infrastructure` | `organizations` | `AddOrganizationsModule` | [business/organizations](../business/organizations.md), [api/organizations](../api/organizations.md) |

## Dependency graph

```
Freight.Api ──► Identity.Application, Identity.Infrastructure
            └─► Organizations.Application, Organizations.Infrastructure

Organizations.Infrastructure ──► Organizations.Application ──► Organizations.Domain ──► BuildingBlocks.Domain
                             └─► BuildingBlocks.Infrastructure      │
                                                                     └─► BuildingBlocks.Application
                                                                     └─► Identity.Contracts   (the only cross-module edge)

Identity.Infrastructure ──► Identity.Contracts   (implements IUserDirectory)
Identity.Contracts      ──► (nothing)
```

The module graph is acyclic: Organizations depends on Identity's contracts, and Identity knows nothing about Organizations.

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

Identity's roles are global: currently only `PLATFORM_ADMIN`, plus `IDENTITY.*` permissions, checked with `[HasPermission]`. The business roles OWNER, ADMIN, MANAGER, DISPATCHER, ACCOUNTANT, DRIVER and MEMBER are **organization-scoped**: they are stored in `organizations.OrganizationRoles` and checked inside the Organizations use cases against the organization in the URL. A global role never grants organization access.
