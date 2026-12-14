# Drivers API

All endpoints require a bearer access token; none is anonymous. Errors are RFC 7807 ProblemDetails with an `errorCode`, as
described in [error-handling.md](error-handling.md). Enum values are UPPER_SNAKE codes, dates are `yyyy-MM-dd`, instants
are ISO-8601 with offset, weights are kg. Collection endpoints take `page` (≥ 1) and `pageSize` (1–100, default 20), and
return `{ items, page, pageSize, totalCount, totalPages }`.

Access rules and the role matrix are in [business/drivers.md, section 3](../business/drivers.md#3-authorization). A
driver, affiliation or assignment the caller is unrelated to is always **404**.

## Own profile: `api/drivers/me`

| Method | Path | Notes |
|---|---|---|
| POST | `/api/drivers/me` | Create the caller's profile `{ professionalSinceYear?, homeBase? }` → 201. One per account (409 `Driver.AlreadyRegistered`). |
| GET | `/api/drivers/me` | 404 `Driver.ProfileNotFound` if none. |
| PUT | `/api/drivers/me` | Update `{ professionalSinceYear?, homeBase? }`. |
| POST | `/api/drivers/me/deactivate` | Stop driving; ends the caller's assignments. |
| POST | `/api/drivers/me/reactivate` | |
| GET | `/api/drivers/me/affiliations` | The caller's affiliations, all statuses. |
| POST | `/api/drivers/me/affiliations/{affiliationId}/resign` | `{ reason }`; ends that organization's assignments of the caller. |

## Drivers: `api/drivers`

| Method | Path | Notes |
|---|---|---|
| GET | `/api/drivers?organizationId&status` | The caller's own profile and drivers affiliated with organizations where the caller has `DRIVERS.DRIVER.READ`. |
| GET | `/api/drivers/{driverId}` | `relation`: `SELF` or `ORGANIZATION`. |

## Licences: `api/drivers/{driverId}/licenses`

| Method | Path | Notes |
|---|---|---|
| POST | `…/licenses` | Driver only. `{ licenseClass, licenseNumber, issuedOn, expiresOn?, issuingAuthority?, documentId? }` → 201 `DRAFT`. A draft reserves nothing: other drivers' records of the number do not block it. |
| GET | `…/licenses?status` | Number masked for organizations. `isValidToday` = verified, issued, not expired. |
| GET | `…/licenses/{licenseId}` | |
| POST | `…/licenses/{licenseId}/submit` | Driver only; → `PENDING_VERIFICATION`. 409 `License.NumberInUse` while another driver has the number pending or verified. |
| POST | `…/licenses/{licenseId}/withdraw` | Driver only; draft or pending → `WITHDRAWN`. |
| GET | `/api/license-classes` | The classes and their limits. |

## Documents (metadata only): `api/drivers/{driverId}/documents`

| Method | Path | Notes |
|---|---|---|
| POST | `…/documents` | Driver only. `{ documentType, originalFileName, contentType, fileSize, issuedAt?, expiresAt? }` → 201 `PENDING_UPLOAD`. No file is uploaded; there is no upload endpoint. |
| GET | `…/documents?documentType&status` | Organizations see `DRIVING_LICENSE` and `HEALTH_CERTIFICATE` only. |
| GET | `…/documents/{documentId}` | |

## Affiliations: `api/organizations/{organizationId}/driver-affiliations`

| Method | Path | Notes |
|---|---|---|
| POST | `…/driver-affiliations` | OWNER/ADMIN. `{ driverUserId, affiliationType: EMPLOYEE\|CONTRACTOR, startDate? }` → 201. The user must be an active member with the DRIVER role and have a driver profile (422 `Affiliation.RequiresDriverMember`). |
| GET | `…/driver-affiliations?status` | The organization's affiliations, all statuses (history). |
| GET | `…/driver-affiliations/{affiliationId}` | |
| POST | `…/driver-affiliations/{affiliationId}/suspend` | `{ reason }` |
| POST | `…/driver-affiliations/{affiliationId}/reactivate` | |
| POST | `…/driver-affiliations/{affiliationId}/terminate` | `{ reason }`; also ends the organization's assignments of the driver. |

**Choosing the driver.** Clients find `driverUserId` with the shared user lookup:
`GET /api/identity/user-lookup?organizationId={organizationId}&email=…` (or `&phoneNumber=%2B84…`). It returns
`{ id, fullName }` for one active account, and is allowed for callers holding `DRIVERS.AFFILIATION.MANAGE` in that
organization. Drivers has no separate lookup endpoint. A found user is only a candidate: creation still requires an active
DRIVER member with a driver profile (422 `Affiliation.RequiresDriverMember`). See [lookups.md](lookups.md).

## Assignments: `api/driver-assignments`

| Method | Path | Notes |
|---|---|---|
| POST | `/api/driver-assignments` | `{ driverId, vehicleId, assignAs: USER\|ORGANIZATION, organizationId?, assignmentType: PRIMARY\|CO_DRIVER, startDate?, endDate? }` → 201. See [business/drivers.md, section 2](../business/drivers.md#assignments). |
| GET | `/api/driver-assignments?driverId&vehicleId&organizationId&status` | Visible: the caller's own, those the caller made as an individual, and those of organizations where the caller has `DRIVERS.ASSIGNMENT.READ`. |
| GET | `/api/driver-assignments/{assignmentId}` | |
| POST | `/api/driver-assignments/{assignmentId}/end` | `{ reason }`; by the assigning party or the driver. |

## Eligibility

`POST /api/drivers/{driverId}/eligibility-checks` with `{ organizationId?, vehicleId? }` → `{ driverId, outcome, reasons:
[{ code, severity, message }], evaluatedAt }`. The organization must be one of the caller's, and the vehicle one the
caller or one of their organizations owns or operates (otherwise 404). The outcome holds at `evaluatedAt` only: an
`ACTIVE` assignment is not a permission to drive later (re-check at dispatch). Reason codes:
[business/drivers.md, section 5](../business/drivers.md#5-eligibility).

## Platform verification: `api/platform/driver-verifications` (global `PLATFORM_ADMIN` only)

| Method | Path | Notes |
|---|---|---|
| GET | `…/licenses` | Licence records pending verification, oldest first. |
| POST | `…/drivers/{driverId}/licenses/{licenseId}/verify` | Supersedes the driver's previous verified record of the class; schedules the expiry reminder. 409 `License.NumberVerifiedForAnotherDriver` while another driver has the number verified (reject this record or resolve the other). |
| POST | `…/drivers/{driverId}/licenses/{licenseId}/reject` | `{ reason }` (required). |
| POST | `…/drivers/{driverId}/suspend` | `{ reason }` (required); ends the driver's assignments. |
| POST | `…/drivers/{driverId}/reinstate` | |

A reviewer cannot review themself or a driver affiliated with an organization they belong to (403
`Verification.ConflictOfInterest`).

## Typical errors

| Status | `errorCode` examples |
|---|---|
| 400 | `License.NumberInvalid`, `License.ClassUnknown`, `Document.TypeInvalid`, `Document.NotUsable`, `Assignment.TypeInvalid`, `Assignment.AssignerInvalid`, `Paging.Invalid` |
| 403 | `Driver.Forbidden`, `Driver.SelfOnly`, `Organization.Forbidden`, `Verification.ConflictOfInterest` |
| 404 | `Driver.NotFound`, `Driver.ProfileNotFound`, `License.NotFound`, `Document.NotFound`, `Affiliation.NotFound`, `Assignment.NotFound`, `Vehicle.NotFound`, `Organization.NotFound` |
| 409 | `Driver.AlreadyRegistered`, `License.NumberInUse`, `License.NumberVerifiedForAnotherDriver`, `Driver.ConcurrentModification` (a concurrent request won; nothing was written: re-read and retry) |
| 422 | `Affiliation.RequiresDriverMember`, `Assignment.DriverNotEligible`, `Assignment.VehicleNotActive`, `Organization.NotActive`, `Driver.AccountNotActive`, and domain rules such as `Assignment.VehicleHasPrimaryDriver`, `Assignment.DriverAlreadyAssigned`, `License.Expired`, `License.Duplicate`, `Affiliation.AlreadyExists`, `Driver.Suspended` |
