# Identity Module

The Identity module covers individual **accounts**:
- credentials and account state;
- sign-in, tokens and sessions;
- **global** (platform-wide) roles and permissions.

It is the first business module, under `src/Modules/Identity/`.

## 1. Architecture

```
src/Modules/Identity/
  Identity.Domain/          User, UserProfile, UserRole, Role, Permission, RolePermission,
                            UserSession (aggregate) + RefreshToken, EmailAddress, PhoneNumber
  Identity.Application/     Use cases (one handler class per use case), ports, password policy, errors, DTOs
  Identity.Infrastructure/  IdentityDbContext (schema "identity"), EF configurations, migrations,
                            repositories, unit of work, BCrypt hasher, JWT issuer, refresh token generator, DI
src/Host/Freight.Api/
  Controllers/AuthController.cs, IdentityUsersController.cs
  Authentication/           JWT bearer setup, session check per request, HttpCurrentUser (ICurrentUser)
  Authorization/            [HasPermission] attribute, permission policy provider + handler
  Extensions/RateLimitingExtensions.cs
```

- Dependencies:
  - `Identity.Application` depends on `Identity.Domain` and `BuildingBlocks.Application`.
  - `Identity.Infrastructure` depends on `Identity.Application` and `BuildingBlocks.Infrastructure`.
  - `Freight.Api` composes it with `services.AddIdentityModule(configuration, connectionString)`.
  - The architecture tests enforce this automatically.
- Controllers call the Identity use cases only. They never touch Infrastructure types.
- No MediatR and no FluentValidation:
  - Use cases are plain scoped classes.
  - DataAnnotations on the request DTOs cover transport validation: presence and size limits.
  - The use cases cover business validation: formats, password policy, duplicates.
- `Identity.Contracts` (added in BE-06, no project references) is the public surface for other modules. It holds the read-only `IUserDirectory` (`GetUserAsync`, which returns `UserIdentity` with normalized e-mail and phone, verification flags, active and full name; and `GetFullNamesAsync`). Identity.Infrastructure implements it with no-tracking queries, and `AddIdentityModule` registers it. Organizations uses it to verify invitation recipients and show member names. Identity publishes no integration events yet.

### Identity vs Organizations

| Identity (this module) | Organizations module (BE-06, see [docs/business/organizations.md](../business/organizations.md)) |
|---|---|
| Individual user accounts, credentials, profile (full name, avatar) | Organizations (shipper companies, carriers, ...) |
| Sign-in, tokens, sessions, lockout, suspension | Organization membership: which users belong to which organization |
| **Global** roles (`PLATFORM_ADMIN`) and permissions | Organization-scoped roles: OWNER, ADMIN, MANAGER, DISPATCHER, ACCOUNTANT, DRIVER, MEMBER. The organization type (SHIPPER, TRANSPORT_COMPANY, ...) is an attribute of the organization, not a role. |
| `IDENTITY.*` permissions | Organization-scoped authorization ("may this user act for this organization?") |

The two concepts are kept apart:
- A user is **not** an organization, and `Users` has no `OrganizationId`.
- One user can belong to several organizations. Those modules reference users by `UserId` only, with no cross-module foreign key.

## 2. Database schema (`identity`)

Migrations: `20261209164822_InitialIdentity`, `20261209171121_AddUserRowVersion`. History table: `identity.__EFMigrationsHistory`.

| Table | Key | Notes |
|---|---|---|
| `Users` | `Id` | `Email`/`NormalizedEmail` (nvarchar 254) and `PhoneNumber`/`NormalizedPhoneNumber` (E.164, varchar 16), each with a **filtered unique index** (`WHERE ... IS NOT NULL`). Check constraint `CK_Users_Identifier`: at least one identifier. `RowVersion` (concurrency token; not part of the domain model). `PasswordHash` (BCrypt). `Status` (`Active`/`Suspended`). `EmailVerified`, `PhoneVerified`, `FailedLoginAttempts`, `LockoutEnd`, `LastLoginAt`, `CreatedAt`, `UpdatedAt`. |
| `UserProfiles` | `Id` | `UserId` (unique, FK to Users, cascade), `FullName`, `AvatarUrl`, timestamps. No date of birth or gender: not needed yet. |
| `Roles` | `Id` | `Code` (unique), `Name`, `Description`, `IsSystemRole`, timestamps. Seed: `PLATFORM_ADMIN`. |
| `Permissions` | `Id` | `Code` (unique, `MODULE.RESOURCE.ACTION`), `Name`, `Description`, `Module`, `CreatedAt`. Seed: `IDENTITY.USER.READ`. |
| `UserRoles` | (`UserId`, `RoleId`) | `AssignedAt`, `AssignedByUserId` (nullable, FK to Users). |
| `RolePermissions` | (`RoleId`, `PermissionId`) | `AssignedAt`. Seed: PLATFORM_ADMIN → IDENTITY.USER.READ. |
| `UserSessions` | `Id` | `UserId`, device name/id, IP, user agent (all optional), `CreatedAt`, `LastActivityAt`, `ExpiresAt`, `RevokedAt`, `RevocationReason`, **`RowVersion`** (concurrency token). |
| `RefreshTokens` | `Id` | `UserId`, `UserSessionId` (FK, cascade), **`TokenHash` binary(32), unique**, `CreatedAt`, `ExpiresAt`, `RevokedAt`, `RevocationReason`, `ReplacedByTokenId` (self-FK), `CreatedByIp`, `RevokedByIp`. |

```
Users 1─1 UserProfiles
Users 1─* UserRoles *─1 Roles 1─* RolePermissions *─1 Permissions
Users 1─* UserSessions 1─* RefreshTokens (ReplacedByTokenId → RefreshTokens)
```

Seed rows use fixed ids (`IdentitySeedData`). **No user account is seeded.**

## 3. Registration (`POST /api/auth/register`)

1. Transport validation: password and full name are required, and lengths are capped.
2. At least one identifier is required.
   - **E-mail:** trimmed, syntax-checked, normalized to lower case.
   - **Phone:** must be international E.164, e.g. `+84901234567`. Spaces, dashes and parentheses are ignored, and `00` is accepted as `+`. National formats are rejected as ambiguous.
3. Full name: whitespace is collapsed; 1–200 characters.
4. Password policy:
   - 8–64 characters and **at most 72 UTF-8 bytes** (BCrypt's input limit);
   - at least one letter and one digit;
   - not equal to the e-mail or phone.

   Then `ConfirmPassword` must match.
5. Duplicate check on the normalized identifiers returns `409 Auth.IdentifierAlreadyRegistered`. A concurrent duplicate is caught by the unique index and gives the same 409.
6. The new `User` is `Active` and **unverified** (`EmailVerified`/`PhoneVerified = false`, because no OTP flow exists yet). It gets a profile and **no roles**. Returns `201` with the safe `UserDto`.

Registration has to reveal that an identifier is taken (409). That endpoint is rate limited.

## 4. Login (`POST /api/auth/login`)

> Browser clients (`X-FP-Client: browser`) receive the refresh token in an HttpOnly cookie instead of the body; see [docs/api/authentication.md](../api/authentication.md). The rules below apply to both transports.

| Situation | Response |
|---|---|
| Unknown or malformed identifier | `401 Auth.InvalidCredentials` (a dummy BCrypt check still runs, so timing is the same) |
| Account temporarily locked | `401 Auth.InvalidCredentials` (dummy check), **same body** as a wrong password |
| Wrong password | `401 Auth.InvalidCredentials`; `FailedLoginAttempts++`. At 5 (configurable), the account is locked for 15 min and the counter resets |
| Correct password, account suspended | `403 Auth.AccountSuspended` (only shown once the password is proven) |
| Success | `200` with tokens. Counters are reset, `LastLoginAt` is set, the hash is upgraded if the work factor was raised, and a new `UserSession` is created with its first refresh token |

**Lockout** (temporary, from `LockoutEnd`) and **suspension** (administrative, `Status = Suspended`) are separate concepts.

Response:

```json
{
  "tokenType": "Bearer",
  "accessToken": "eyJ...",
  "accessTokenExpiresAt": "2026-12-10T08:15:00+00:00",
  "refreshToken": "q3Jx...43 chars",
  "refreshTokenExpiresAt": "2026-12-17T08:00:00+00:00",
  "sessionId": "0193...",
  "user": { "id": "...", "email": "...", "emailVerified": false, "phoneNumber": null, "phoneVerified": false,
            "status": "Active", "fullName": "...", "avatarUrl": null, "createdAt": "...", "lastLoginAt": "...",
            "roles": [], "permissions": [] }
}
```

## 5. JWT configuration

| Setting | Default | Notes |
|---|---|---|
| `Jwt:Issuer` | `FreightPlatform` | validated |
| `Jwt:Audience` | `FreightPlatform.Clients` | validated |
| `Jwt:AccessTokenLifetime` | `00:15:00` | must be between 1 min and 1 h |
| `Jwt:SigningKey` | **none** | **Secret.** HMAC-SHA256 key, ≥ 32 bytes. Never in `appsettings*.json`. |

- Tokens are HS256 only. Validation checks the signature, issuer, audience, lifetime and expiry, with 30 s clock skew.
- Claims:
  - `sub` (user id)
  - `jti`
  - `sid` (session id)
  - `iat`, `nbf`, `exp`, `iss`, `aud`
  - one `role` per assigned global role
- No e-mail, phone, name or other personal data is included.
- The API **fails at startup** if `Jwt` is invalid, e.g. a missing or short key. The error message explains how to configure it. No key is ever generated automatically.

**Development setup (once per machine):**

```powershell
# 64 random bytes, base64
$key = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(64))
dotnet user-secrets set "Jwt:SigningKey" $key --project src/Host/Freight.Api
```

**Other environments:** set the `Jwt__SigningKey` environment variable from a secret store, such as Key Vault or the CI/CD secret store.
- Use a different key per environment.
- Rotating the key invalidates every access token. Refresh tokens are unaffected; clients refresh.

## 6. Refresh token rotation (`POST /api/auth/refresh-token`)

- **Token format and storage:**
  - Refresh tokens are 32 bytes from the OS CSPRNG, base64url-encoded (43 characters).
  - Only **SHA-256(token)** is stored, with a unique index. The raw token is returned once and never persisted or logged.
  - SHA-256 is enough because the token has full 256-bit entropy, and it allows an indexed lookup.
- **Rotation steps:**
  1. Find the token by hash. If unknown or malformed, return `401 Auth.InvalidRefreshToken`.
  2. Load its session, with the presented token and any active token.
  3. Check the user. If the user no longer exists or is suspended, revoke the session (`AccountInactive`) and return 401.
  4. Apply the domain rules in `UserSession.Refresh`:
     - The presented token was already **rotated**: within the grace period `409 Auth.RefreshTokenAlreadyRotated`, after it **reuse** (section 7).
     - The token was revoked for another reason (logout, password change): 401.
     - The session is revoked or past its absolute `ExpiresAt`: 401.
     - The token is expired: 401.
     - Otherwise: revoke the presented token (`Rotated`, with `ReplacedByTokenId` and `RevokedByIp`) and issue a successor. The successor expires at the earlier of `now + RefreshTokenLifetime` (7 d) and the session expiry (30 d).
  5. Commit everything in **one `SaveChanges`**, which is one transaction. Then issue a new access token.
- Rotation always creates a new row. It never updates a token value in place, so the chain stays auditable.
- **Concurrency:** every change of a session or its tokens updates the `UserSessions` row, whose `RowVersion` is a concurrency token (the unit of work enforces this even when no session column changes).
  - When two requests present the same token at once, only the first commit succeeds, so **at most one refresh can ever succeed per token**.
  - The loser gets a concurrency conflict, re-reads the session and answers `409 Auth.RefreshTokenAlreadyRotated`. It does **not** revoke the session: the winner's new tokens stay valid.
  - Clients should serialize refreshes. On 409, use the tokens returned to the other request; do not discard the session.
  - Real SQL Server tests fire 8 parallel refreshes (one 200, seven 409, winner's tokens usable) and repeat a 2-request race.

## 7. Token reuse detection

- Presenting a token that was **already rotated**, more than `Identity:RefreshTokenReuseGracePeriod` (default 10 s) after its rotation, means two parties hold the same token family. One of them is probably an attacker who stole it. In that case the API:
  - revokes the **whole session** (`ReuseDetected`), including the newest token;
  - returns 401;
  - logs a warning with user, session and IP. Tokens are never logged.
- The legitimate client then has to sign in again. Its access token also stops working immediately (section 8).
- A token revoked by logout or a password change is simply rejected. That is not treated as reuse.
- **Grace period (trade-off).** Within the grace period an old token is rejected with 409 and the session is kept. This prevents logging out legitimate clients that send two refreshes at once or retry after a lost response.
  - It never issues tokens: the single-success guarantee is unchanged.
  - The cost: if an attacker rotates a stolen token first and the legitimate client presents it within the grace period, the session is not revoked at that moment. It is revoked as soon as the old token is presented after the window. Keep the window short (maximum 1 min). `00:00:00` disables it.
  - A request that loses a concurrent race is never treated as reuse, even with a zero grace period, because both requests loaded the token while it was still valid.

## 8. Session management

- **Sessions:**
  - Each login creates a `UserSession` (one device or client). A user may have many.
  - The session stores only user-visible metadata: device name and id (if the client sends them), IP and user agent. There is no fingerprinting.
  - It has an absolute lifetime (`Identity:SessionLifetime`, default 30 days); then the user must sign in again.
- **Access tokens follow the session:** on every authenticated request, after JWT validation, the API checks that the token's `sid` session is active and the account `Active`. So logout, logout-all, a password change, reuse detection and suspension apply **immediately**, not after the access token expires. This costs one indexed query per request. The same query returns the user's **current** roles (section 9).
- **Endpoints:**
  - **`POST /api/auth/logout`** (anonymous, body `{ "refreshToken": "..." }`): revokes the session that owns the token. Always returns `204` (idempotent; unknown tokens are ignored), so it can't be used to probe tokens. A logout racing a refresh is retried, so `204` always means the session is revoked.
  - **`POST /api/auth/logout-all`** (authenticated): revokes every active session and refresh token of the current user (`LogoutAll`). In browser mode it also deletes the refresh cookie ([docs/api/authentication.md](../api/authentication.md)).
  - **`POST /api/auth/change-password`** (authenticated): verifies the current password. A wrong one counts as a failed attempt, and lockout applies. It then applies the password policy, stores the new hash and **revokes every session, including the current one** (`PasswordChanged`), all in one transaction. Returns `204`; every client must sign in again.
- Revoked sessions and tokens are **kept** for audit, with `RevokedAt`, `RevocationReason` and `RevokedByIp`. Cleaning up old rows is future work.

## 9. Authorization and permissions

- **Secure by default:** every controller action requires an authenticated user (`MapControllers().RequireAuthorization()`) unless marked `[AllowAnonymous]`.
  - Anonymous endpoints: register, login, refresh-token, logout, and the health checks.
  - OpenAPI is anonymous too, and is mapped in Development only.
- **Roles:** `[Authorize(Roles = "PLATFORM_ADMIN")]` works through `role` claims. The token's role claims can be stale (issued before a role was removed), so on every request they are **replaced with the user's current roles** from the database, in the same query as the session check. Removing a role therefore applies immediately to existing tokens. The token's role claims are informational for clients only.
- **Permissions:** `[HasPermission(IdentityPermissions.UserRead)]` creates a `Permission:IDENTITY.USER.READ` policy on demand.
  - The handler checks the user's permissions **in the database**, through their roles, so a change takes effect without waiting for a new token.
  - Permissions are not put in the JWT.
- The user id always comes from the validated token (`ICurrentUser`/`sub`), **never from the request body**.
- Seeded:
  - global role `PLATFORM_ADMIN`;
  - permission `IDENTITY.USER.READ`, used by `GET /api/identity/users/{userId}`.
- Other permissions are added when an endpoint enforces them.
- Business roles are **not** global roles: SHIPPER, VEHICLE_OWNER, DRIVER, CARRIER_ADMIN, DISPATCHER, ACCOUNTANT. They belong to the Organizations module, scoped to an organization.

**Granting the first platform administrator.** No API, seed or registration path grants `PLATFORM_ADMIN`. An operator grants it once, deliberately, with SQL:

```sql
INSERT INTO [identity].[UserRoles] (UserId, RoleId, AssignedAt, AssignedByUserId)
SELECT u.Id, r.Id, SYSDATETIMEOFFSET(), NULL
FROM [identity].[Users] u CROSS JOIN [identity].[Roles] r
WHERE u.NormalizedEmail = N'admin@example.com' AND r.Code = 'PLATFORM_ADMIN'
  AND NOT EXISTS (SELECT 1 FROM [identity].[UserRoles] x WHERE x.UserId = u.Id AND x.RoleId = r.Id);
```

The user must sign in again to get a token with the `role` claim. Permission checks work right away.

## 10. API endpoints

| Method | Path | Auth | Success | Errors |
|---|---|---|---|---|
| POST | `/api/auth/register` | anonymous, rate limited | 201 `UserDto` | 400 validation, 409 duplicate, 429 |
| POST | `/api/auth/login` | anonymous, rate limited | 200 tokens | 400, 401 `Auth.InvalidCredentials`, 403 `Auth.AccountSuspended`, 429 |
| POST | `/api/auth/refresh-token` | anonymous, rate limited | 200 tokens | 400, 401 `Auth.InvalidRefreshToken`, 409 `Auth.RefreshTokenAlreadyRotated`, 429 |
| POST | `/api/auth/logout` | anonymous, rate limited | 204 (always) | 400 (missing body), 429 |

Login, refresh-token, logout and logout-all also have a browser mode (HttpOnly refresh cookie, origin-checked), documented in [docs/api/authentication.md](../api/authentication.md); browser-mode guard errors add 400 `Auth.ClientModeInvalid` / `Auth.RefreshTokenNotAllowedInBody`, 403 `Auth.BrowserOriginNotAllowed` and 415 `Auth.BrowserContentTypeInvalid`.
| POST | `/api/auth/logout-all` | bearer | 204 (browser mode also deletes the refresh cookie) | 401; browser-mode guard errors |
| POST | `/api/auth/change-password` | bearer, rate limited | 204 | 400 (`Auth.InvalidCurrentPassword`, policy), 401, 403 `Auth.AccountTemporarilyLocked`, 429 |
| GET | `/api/auth/me` | bearer | 200 `UserDto` (with roles and permissions) | 401 |
| GET | `/api/identity/users/{userId}` | bearer + `IDENTITY.USER.READ` | 200 `UserDto` | 401, 403, 404 |
| GET | `/api/identity/user-lookup?email=\|phoneNumber=&vehicleId=\|organizationId=` | bearer + scoped context (see below), rate limited per user | 200 `{ id, fullName }` | 400 validation / `User.LookupIdentifierInvalid`, 401, 403, 404 (context, or `User.NotFound`), 422, 429 |

**User lookup.** Finds one **active** account by an exact e-mail address or E.164 phone number. Clients use it to choose an agreement operator or an affiliation driver without typing ids. It uses no global permission. The caller names a `vehicleId` and needs `VEHICLES.AGREEMENT.MANAGE` there, evaluated by Vehicles, or names an `organizationId` and needs `DRIVERS.AFFILIATION.MANAGE` there, evaluated by Drivers. `PLATFORM_ADMIN` grants nothing here. The full contract is in [docs/api/lookups.md](../api/lookups.md).

Every error is an RFC 7807 ProblemDetails with `errorCode`, `traceId` and `instance` (see [docs/api/error-handling.md](../api/error-handling.md)).

```bash
curl -X POST http://localhost:5252/api/auth/register -H "Content-Type: application/json" \
  -d '{"email":"driver@example.com","password":"Correct-horse-42","confirmPassword":"Correct-horse-42","fullName":"Nguyen Van A"}'

curl -X POST http://localhost:5252/api/auth/login -H "Content-Type: application/json" \
  -d '{"identifier":"driver@example.com","password":"Correct-horse-42","deviceName":"Pixel 9"}'

curl http://localhost:5252/api/auth/me -H "Authorization: Bearer <accessToken>"

curl -X POST http://localhost:5252/api/auth/refresh-token -H "Content-Type: application/json" -d '{"refreshToken":"<refreshToken>"}'

curl -X POST http://localhost:5252/api/auth/change-password -H "Authorization: Bearer <accessToken>" -H "Content-Type: application/json" \
  -d '{"currentPassword":"Correct-horse-42","newPassword":"Another-pass-7","confirmNewPassword":"Another-pass-7"}'

curl -X POST http://localhost:5252/api/auth/logout -H "Content-Type: application/json" -d '{"refreshToken":"<refreshToken>"}'
curl -X POST http://localhost:5252/api/auth/logout-all -H "Authorization: Bearer <accessToken>"
```

## 11. Development setup

1. Set the JWT signing key with user secrets (section 5).
2. Apply the Identity migrations to the local database:

   ```bash
   dotnet tool restore
   dotnet ef database update --project src/Modules/Identity/Identity.Infrastructure --startup-project src/Host/Freight.Api --context IdentityDbContext -- --environment Development
   ```

   Migrations are never applied at startup. In production, deploy a reviewed idempotent script or a migration bundle (see [docs/database](../database/README.md)):

   ```bash
   dotnet ef migrations script --idempotent --project src/Modules/Identity/Identity.Infrastructure --startup-project src/Host/Freight.Api --context IdentityDbContext --output identity.sql
   ```

3. Start the API: `dotnet run --project src/Host/Freight.Api`.

Configuration (`appsettings.json`, none of it secret):

| Key | Default |
|---|---|
| `Identity:MaxFailedLoginAttempts` | 5 |
| `Identity:LockoutDuration` | `00:15:00` |
| `Identity:RefreshTokenLifetime` | `7.00:00:00` |
| `Identity:RefreshTokenReuseGracePeriod` | `00:00:10` (0 to `00:01:00`; see section 7) |
| `Identity:SessionLifetime` | `30.00:00:00` (must be ≥ refresh token lifetime) |
| `Identity:PasswordHashing:WorkFactor` | 12 (10–20 accepted) |
| `RateLimiting:Auth:PermitLimit` / `WindowSeconds` | 10 per 60 s per client IP |
| `RateLimiting:Lookup:PermitLimit` / `WindowSeconds` | 30 per 60 s per authenticated user (user lookup and organization directory together; anonymous: per IP) |

**Tests:**
- Unit tests use in-memory fakes.
- The opt-in SQL Server tests (`FREIGHTPLATFORM_TEST_SQLSERVER`) migrate a temporary database and run the full flows.
- Test hosts use a random signing key per run.

## 12. Security considerations

- **Passwords:**
  - Hashed with BCrypt (BCrypt.Net-Next, per-hash salt, configurable work factor, at least 10, default 12). Hashes are upgraded on login when the work factor is raised.
  - The 72-byte limit is enforced: such passwords are rejected at registration and password change, and at login input over 72 bytes never verifies (BCrypt alone would compare only the first 72 bytes).
  - Passwords are never logged or returned. `UserDto` has no hash fields, and a test checks this.
- **Enumeration:**
  - Login returns one generic error for an unknown account, a wrong password or a locked account, with the same BCrypt cost in each case.
  - Suspension is only revealed after a correct password.
  - Registration has to reveal duplicates, so it is rate limited.
  - Logout always returns 204.
  - **User lookup** (`GET /api/identity/user-lookup`) keeps this stance:
    - it matches only an exact identifier the caller already knows, with no name search and no listing;
    - an unknown account and a suspended account get the same 404 `User.NotFound`, so suspension is never revealed;
    - it returns only `id` and `fullName`;
    - only callers managing a concrete vehicle or organization can use it, and each user may make 30 lookups per minute;
    - the identifier format is checked only after authorization;
    - identifiers are never logged.
    - A lookup is not an authorization to use the account: agreement and affiliation creation check the user again.
- **Tokens:**
  - Access tokens are short-lived (15 min, at most 1 h), HS256 with a ≥ 256-bit secret key, and checked for issuer and audience.
  - Every request also checks the session.
  - Refresh tokens are random, stored as hashes, rotated on every use, with reuse detection.
  - Refresh is atomic and protected against concurrent use by the session's `RowVersion`: one winner, losers get 409, the session survives.
- **Lockout:**
  - 5 failures lock the account for 15 min, which limits online guessing.
  - Failures are counted under concurrency: the account's `RowVersion` makes parallel attempts conflict and retry, so sending guesses in parallel cannot bypass the limit.
  - Note: an attacker who knows an identifier can keep an account locked. The per-IP rate limit reduces this.
- **Rate limiting:** a fixed window per client IP on the auth endpoints, returning 429 ProblemDetails with `Retry-After`. Behind a reverse proxy or load balancer, set `ReverseProxy:KnownProxies`/`KnownNetworks` so forwarded headers are trusted from the proxy only, or all clients share one IP ([docs/api/authentication.md](../api/authentication.md#reverse-proxy-and-https)).
- **Browser clients:** the refresh token lives only in an HttpOnly, `Secure` (outside Development), `SameSite=Lax`, host-only cookie on `/api/auth`; browser-mode requests must pass an exact-origin, JSON-only, custom-header CSRF guard ([docs/api/authentication.md](../api/authentication.md)).
- **Privilege:** no self-registration path assigns a role, and no default admin account exists. `PLATFORM_ADMIN` is granted explicitly (section 9).
- **Errors:** ProblemDetails never contain stack traces, SQL or token-validation details. 401 responses carry no reason.
- **Secrets:** the signing key comes only from user secrets, environment variables or a secret store, and startup fails without it. `appsettings*.json` contain no secret.
- **Not implemented yet:**
  - e-mail and phone verification (OTP);
  - password reset;
  - MFA;
  - administrative user management endpoints (suspend, assign role);
  - cleanup of expired sessions and tokens;
  - signing-key rotation with key ids (`kid`);
  - organization-scoped authorization.
