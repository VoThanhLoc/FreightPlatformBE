# Authentication transports: browser cookie mode and native body mode

The endpoints that handle the refresh token (`login`, `refresh-token`, `logout`, and the cookie clean-up of `logout-all`) serve two transports. Both modes run the same Identity
use cases (`LoginHandler`, `RefreshTokenHandler`, `LogoutHandler`, `LogoutAllHandler`), so password checks, lockout, rotation, reuse
detection, the 10-second grace period, row-version concurrency and the session lifetimes are identical. Only the
transport differs. Identity rules are in [docs/identity/README.md](../identity/README.md).

| | Native mode (Flutter, other native clients) | Browser mode (Angular Portal and Admin) |
|---|---|---|
| Selected by | no `X-FP-Client` header | `X-FP-Client: browser` |
| Refresh token travels in | JSON request and response bodies | the HttpOnly cookie only |
| Access token | JSON body, held by the client | JSON body, held in memory by the SPA |
| CSRF/origin guard | not applied (nothing is read from cookies) | applied (see below) |

## Production topology and cookie decision (final)

Recorded 2026-12-11. These are the agreed production values; change them only with a new architecture decision.

- **Domain:** `kenhhangnhanh.com.vn`.
- **Same origin:** the Portal, Admin and API share one origin. The API is exposed under `/api` through a TLS-terminating reverse proxy. There is no separate API subdomain.
- **Subdomains:** any subdomains are managed by the company only. No customer-controlled or third-party-controlled sibling subdomains are planned.
- **Cookie:** `__Secure-FreightPlatform.Refresh`, `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/api/auth`, host-only (no `Domain`), and `Expires`/`Max-Age` from the refresh token's own expiry.
- **The `__Secure-` prefix is kept on purpose; `__Host-` is not used.** `__Host-` would require `Path=/`, which would send the refresh token with every request to the host instead of only to `/api/auth`. The risk `__Host-` would remove is cookie tossing from a sibling subdomain (see Known limitations). That risk is accepted because no untrusted party controls a subdomain.
- **Never set `Domain`,** including to `kenhhangnhanh.com.vn`. Setting it would send the cookie to every subdomain. The code has no `Domain` option, so this cannot be configured by mistake.
- **Allowed origin:** `BrowserSession__AllowedOrigins__0=https://kenhhangnhanh.com.vn` (exact match). If the SPAs are also served from another host name, such as `www.kenhhangnhanh.com.vn`, that host is a different origin: add it as a separate entry, or better, redirect it to the canonical host at the proxy.

## Client-mode marker `X-FP-Client`

- **Absent:** native mode. This is the original contract, and it is unchanged. The refresh cookie is never read or set, even when a browser attaches it.
- **Exactly one header with the exact value `browser`** (case-sensitive): browser mode.
- **Any other value, or a repeated header:** `400 Auth.ClientModeInvalid`.
- The marker selects a transport. It is **not a secret** and **not, by itself, CSRF protection**.
- It only affects `login`, `refresh-token`, `logout` and `logout-all`. Every other endpoint ignores it.

## Refresh cookie

| Attribute | Production (`appsettings.json`) | Development (`appsettings.Development.json`) |
|---|---|---|
| Name | `__Secure-FreightPlatform.Refresh` | `FreightPlatform.Refresh` |
| `HttpOnly` | yes | yes |
| `Secure` | yes | **no**: the Angular dev servers proxy over plain HTTP (`http://localhost:4200` and `:4300` → `http://localhost:5252`) |
| `SameSite` | `Lax` | `Lax` |
| `Path` | `/api/auth` | `/api/auth` |
| `Domain` | none (host-only) | none |
| `Expires` / `Max-Age` | the refresh token's own expiry (7-day sliding, capped by the 30-day session) | same |

- Every response that sets or deletes the cookie has `Cache-Control: no-store`.
- A deletion uses the same name, path, `SameSite`, `Secure` and `HttpOnly` as the issued cookie, with an expiry in the past.
- The cookie value is an ordinary refresh token, stored only as its SHA-256 hash.
- The value is never logged and never appears in a body or in any header other than `Set-Cookie`.

**Startup validation** (`BrowserSessionOptionsValidator`) refuses to start when:
- `SecureCookie` is false outside Development;
- a `__Secure-` or `__Host-` name is used without `Secure`, or `__Host-` is used with a path other than `/`;
- `SameSite` is `None`;
- the path does not cover `/api/auth`;
- an origin is not an exact, lower-case `scheme://host[:port]`. Wildcards, paths and user info are refused, and `http` is allowed only in Development.

The Development exception is limited to that environment's settings file, and production values are never weakened for it.

## CSRF and origin protection (browser mode)

`BrowserClientGuardFilter` runs on `login`, `refresh-token`, `logout` and `logout-all` as a resource filter (for `logout-all`, after bearer authentication and authorization). A unit test fails if any action that uses the refresh cookie lacks the guard. That is after rate limiting, but before model binding and the use case. A refused request therefore:
- reads no cookie;
- touches no session;
- sets or deletes no cookie;
- is logged with its reason and `Origin`, but never with the cookie value.

| # | Check | Failure |
|---|---|---|
| 1 | Marker is exactly `browser` | 400 `Auth.ClientModeInvalid` |
| 2 | `Content-Type` is `application/json` (parameters such as `charset` allowed) | 415 `Auth.BrowserContentTypeInvalid` |
| 3 | `Sec-Fetch-Site`, **when sent**, is `same-origin` | 403 `Auth.BrowserOriginNotAllowed` |
| 4 | `Origin` is present, appears once, and **exactly** equals an entry of `BrowserSession:AllowedOrigins` | 403 `Auth.BrowserOriginNotAllowed` |
| 5 | (`refresh-token`, `logout`) the body has no `refreshToken` | 400 `Auth.RefreshTokenNotAllowedInBody` |

Why this holds:

- **Cross-site attackers cannot use browser mode.**
  - An HTML form cannot set a custom header or a JSON content type.
  - A cross-origin `fetch` with either one needs a CORS preflight, and the API grants none: CORS is not enabled, and there is no `AllowAnyOrigin` or `AllowCredentials`.
- **Even a request that skipped the preflight would fail.** For example, a buggy browser or a plugin still carries the attacker's `Origin`, which is not on the allow-list.
- **Native mode never reads the cookie,** so a forged native-mode request carries no credential an attacker could not already supply.
- **A missing `Origin` is refused.** Browsers send `Origin` on every `POST`, including same-origin ones. A missing value means a non-browser client, which must use native mode.
- **`Sec-Fetch-Site` is defence in depth.** Older browsers omit it, so it is only enforced when present.
- **`SameSite=Lax` is an additional layer, not the defence.**
- **Login CSRF** (logging a victim into the attacker's account) is blocked by the same checks: browser-mode login sets the cookie only after they pass. A cross-site native login sets no cookie.
- **The `Origin` value is the browser-supplied request header.** `X-Forwarded-Host` and `Host` are never used for this decision.
- **An empty `AllowedOrigins`** (the production default until deployment configuration supplies the public origin) disables browser mode. Native mode keeps working.

## Endpoints

All three are `[AllowAnonymous]`, use the existing `auth` rate-limit policy (fixed window per client IP), and return RFC 7807 ProblemDetails with `errorCode` and `traceId`. Refused browser requests count against the rate limit too.

### `POST /api/auth/login`

**Browser mode**
- **Headers:** `X-FP-Client: browser`, `Content-Type: application/json`, `Origin` (sent by the browser).
- **Body:** `{ "identifier", "password", "deviceName"?, "deviceId"? }`. This is the same as native.
- **200:** sets the cookie and returns `{ tokenType, accessToken, accessTokenExpiresAt, refreshTokenExpiresAt, sessionId, user }`. **There is no `refreshToken`.**
- **Errors:**
  - 400 validation;
  - 401 `Auth.InvalidCredentials`;
  - 403 `Auth.AccountSuspended`;
  - 429.

  A failed login sets no cookie and leaves an existing cookie alone.
- **Re-login over an existing cookie:** after the new sign-in has succeeded, the session the old cookie belongs to is signed out through the existing logout use case (revocation reason `Logout`), then the cookie is replaced. This applies whoever owned the old session, for example a different user on a shared computer, because that browser session is being replaced either way. An unknown, malformed or already revoked old cookie is ignored. If signing out the old session fails unexpectedly (a 500 after the new session was committed), the old cookie is kept and the unused new session simply expires.
- **Guard errors:** see the table above.

**Native mode:** unchanged. The 200 body includes `refreshToken` and no cookie is set.

### `POST /api/auth/refresh-token`

**Browser mode**
- **Headers:** as for login. The cookie is sent automatically because its path covers `/api/auth`.
- **Body:** `{}`.
- **200:** the cookie is **rotated**. The body has the same shape as browser login, without `refreshToken`.
- **401 `Auth.InvalidRefreshToken`** for a missing, malformed, unknown, expired or revoked cookie, or for reuse after the grace period (which revokes the whole session): the cookie is **deleted**.
- **409 `Auth.RefreshTokenAlreadyRotated`:** the cookie is **left as is**, because a concurrent request rotated it and that response carries the current cookie. The session is not revoked. A 409 is not a successful refresh: the client should retry once with the cookie it now holds, and the FE phase will coordinate tabs.
- **Other errors:** 400 (bad marker, or `refreshToken` sent in the body), 403, 415, 429.

**Native mode:** unchanged. The body is `{ "refreshToken" }` (required, 400 if missing), and the 200 body contains the new `refreshToken`.

### `POST /api/auth/logout`

**Browser mode**
- **Body:** `{}`.
- **204, always,** whether the cookie was valid, unknown, missing or already revoked. The cookie is always deleted.
- **Effect:** the session of the cookie's token is revoked (`Logout`). Portal and Admin share the host and therefore the cookie and session, so logging out from either ends both. Their in-memory access tokens stop working at once, because the session is checked on every request.
- **Errors:** guard errors, 400 if `refreshToken` is in the body, 429.

**Native mode:** unchanged. The body is `{ "refreshToken" }`, and the response is always 204.

### `POST /api/auth/logout-all`

- **Authentication:** a bearer access token, as before; not rate-limited, as before.
- **Effect:** every active session of the user is revoked with reason `LogoutAll`. Revocation is the unchanged `LogoutAllHandler`.
- **Browser mode** (`X-FP-Client: browser`, guarded like the other cookie endpoints, body `{}`): the 204 also deletes the refresh cookie with the same attributes it was issued with. A refused browser request (403, 400 or 415) revokes nothing and touches no cookie.
- **Native mode:** unchanged. 204, and no `Set-Cookie`.
- **Missing or invalid access token:** 401 before any browser handling.

## Reverse proxy and HTTPS

Production runs behind a TLS-terminating reverse proxy on the same origin as the SPAs (`/api` is forwarded to Freight.Api).

- **Configuration:** `ReverseProxy:KnownProxies` (IP addresses) and `ReverseProxy:KnownNetworks` (CIDR).
- **When both are empty** (the default), forwarded headers are **ignored entirely**. Even ASP.NET Core's default loopback trust is removed.
- **When configured,** the `ForwardedHeaders` middleware runs first in the pipeline and accepts headers only from those addresses:
  - only `X-Forwarded-For` (client IP, used by the rate limiter) and `X-Forwarded-Proto` (HTTPS detection) are read;
  - one hop (`ForwardLimit = 1`);
  - `X-Forwarded-Host` is **never** trusted.
- Invalid addresses fail startup.
- **The proxy must:**
  - terminate HTTPS and forward to the API over a private network;
  - **overwrite**, not append, `X-Forwarded-For` with the client address, and set `X-Forwarded-Proto: https`;
  - pass through `Origin`, `Sec-Fetch-Site`, `Cookie`, `X-FP-Client` and `Content-Type` unchanged;
  - not cache `/api/auth/*`.
- **Production settings to supply** (environment variables or the deployment's configuration source, not `appsettings.json`):
  - `BrowserSession__AllowedOrigins__0=https://kenhhangnhanh.com.vn` (see the production topology section)
  - `ReverseProxy__KnownProxies__0=<proxy IP>` and/or `ReverseProxy__KnownNetworks__0=<cidr>`
- **The `Secure` cookie attribute does not depend on HTTPS detection:** it is set from configuration. A misconfigured proxy cannot silently downgrade it.
- **Without proxy configuration,** rate limiting keys on the proxy's address, so all clients share one bucket. That is the existing behaviour, which is now configurable.

## Known limitations

- There is no antiforgery token. Protection relies on exact `Origin` matching, the JSON content type, the custom header (which forces a preflight that is never granted) and fetch metadata. That is sufficient for a same-origin deployment without CORS. If cross-origin browser clients are ever introduced, revisit this together with a CORS policy.
- **Cookie tossing from sibling subdomains.** The `__Secure-` prefix forces `Secure` but, unlike `__Host-`, does not stop an HTTPS page on a sibling subdomain of the same registrable domain from planting a cookie with the same name (with `Domain=<parent>`). That would make the browser present a refresh token the attacker owns (session fixation). **Decision (2026-12-11): accepted, and `__Secure-` is kept.** Every subdomain of `kenhhangnhanh.com.vn` is controlled by the company, so no untrusted party can plant the cookie. **Revisit this before** any subdomain hosts customer- or third-party-controlled content, or before anyone outside the platform team gets a subdomain or a certificate for one. The remedy then is `__Host-FreightPlatform.Refresh` with `CookiePath=/`, which the startup validator already accepts.
- `change-password` also revokes every session but, like the other non-cookie endpoints, does not delete the browser cookie. The next browser refresh returns 401 and deletes it.
- Browser-mode endpoints are only exercised by automated tests. The Angular apps still use native mode until FE Phase 2.
