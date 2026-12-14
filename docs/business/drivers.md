# Drivers module

The Drivers module (BE-08) manages driver profiles, driving licence records and their verification, drivers'
affiliations with transport organizations, driver-to-vehicle assignments, driver document metadata, licence-expiry
reminders and driver eligibility. API: [docs/api/drivers.md](../api/drivers.md). Schema: [docs/database/README.md,
section 13](../database/README.md#13-drivers-schema).

Out of scope: shipments, quotations, transport execution, GPS, payments, notification delivery, document file storage.

## 1. Decisions

These were confirmed for BE-08:

| Question | Decision |
|---|---|
| Driver and Identity | A driver profile **requires an Identity account**: one profile per account, created by the account holder (`POST /api/drivers/me`). Organizations never create drivers or enter personal data for them. |
| How a driver joins an organization | Through the **existing Organizations invitation flow**: the user accepts an invitation with the `DRIVER` role. OWNER/ADMIN can then create an affiliation only for an active member with the `DRIVER` role who has a driver profile. Accepting the invitation is the driver's consent; there is no second consent flow. |
| Licence classes | Vietnam's classes under the 2024 Road Traffic Order and Safety Law (effective 2025) plus still-valid pre-2025 classes, seeded as **configurable data**. The weight and trailer limits below are a technical starting point and **must be confirmed by the business** before they are relied on. |
| Assignment conflicts | A vehicle has at most **one PRIMARY driver** at a time plus any number of **CO_DRIVERs**; a driver drives **one vehicle** at a time. Only the vehicle's verified owner or an operator under an operating agreement in effect may assign. |

## 2. Domain model

| Entity | Role |
|---|---|
| `Driver` (aggregate root) | The profile of one Identity user: `DriverCode` (`DRV-` + 12 hex), status, optional years of experience and home base. Owns its licence records and affiliations. |
| `DriverLicense` | One licence class as recorded on a licence: number, class, issue date, expiry (required when the class expires), issuing authority, optional document reference, verification state. |
| `LicenseClass` | Master data: code, regime (`CURRENT` / `LEGACY`), max vehicle gross weight, max trailer gross weight, whether semi-trailer combinations are allowed, whether licences expire, active flag. |
| `DriverAffiliation` | The driver's relationship with one organization: `EMPLOYEE` or `CONTRACTOR`, start/end dates, status. |
| `DriverVehicleAssignment` (aggregate root) | Driver ↔ vehicle, `PRIMARY` or `CO_DRIVER`, start/end dates, the assigning party (user or organization). |
| `ConcurrencyLock` | A versioned row per driver, per vehicle and per licence number, read and touched by the decisions that depend on state outside one aggregate (assignments, licence-number ownership; see section 6). |
| `DriverDocument` (aggregate root) | Document metadata (`DRIVING_LICENSE`, `HEALTH_CERTIFICATE`, `IDENTITY_CARD`, `OTHER`) with a server-generated storage key. |
| `LicenseExpiryReminder` | A scheduled reminder per verified licence record (section 7). |
| `DriverAuditEntry` | Append-only audit trail of sensitive actions; never contains licence numbers or personal data. |

Users, organizations and vehicles are referenced by id only; nothing in schema `drivers` has a foreign key to another
module.

### Driver lifecycle

`ACTIVE` ⇄ `INACTIVE` (the driver stops / resumes driving; deactivation ends their assignments) and `ACTIVE`/`INACTIVE`
→ `SUSPENDED` → `ACTIVE` (platform operator only, with a reason; suspension ends assignments). A suspended driver
cannot update the profile, record, submit or withdraw licences, or be affiliated or have an affiliation reactivated, and
is ineligible for new assignments (`DRIVER_NOT_ACTIVE`); affiliations can still be suspended or terminated.

### Licence records

`DRAFT` → `PENDING_VERIFICATION` → `VERIFIED` | `REJECTED`; `DRAFT`/`PENDING_VERIFICATION` → `WITHDRAWN`;
`VERIFIED` → `SUPERSEDED` (when a renewal of the same class is verified).

- Numbers are normalized (upper-case ASCII letters and digits; spaces, `-` and `.` removed), 6–20 characters with at
  least one digit.
- Dates: not issued in the future; an expiry is required for classes that expire and must be after the issue date; an
  already-expired licence cannot be recorded, submitted or verified.
- A driver records the same number, class and issue date only once while it is on record (draft, pending or verified).
  A driver reuses their own number freely across classes and renewals.
- **Licence-number ownership across drivers** (`LicenseNumberOwnership`):
  - **Drafts reserve nothing.** Any driver may record a draft with a number another driver holds, so nobody can block a
    real holder by typing their number in.
  - **Submitting** is refused with `409 License.NumberInUse` while another driver has the number pending verification
    or verified.
  - **Verifying** re-checks: it is refused with `409 License.NumberVerifiedForAnotherDriver` while another driver has
    the number verified. Another driver's *pending* record does not block it: the reviewer decides which claim is
    genuine and rejects the other.
  - Both checks run under the licence-number lock (section 6), so two concurrent submissions or verifications of one
    number by different drivers cannot both succeed; the loser gets `409 Driver.ConcurrentModification`, writes nothing,
    and a retry gets the ownership conflict above.
  - Someone could still *submit* another person's number first; the real holder's submission is then refused until a
    platform reviewer rejects the false claim. The conflict is visible in the review queue rather than silently lost.
- Only the driver records, submits and withdraws; only a platform operator verifies or rejects (with a reason). Records
  are never deleted: history is kept.
- **Valid** means: verified, issued on or before today and not past its expiry date (UTC dates).

### Licence classes (seeded)

| Code | Regime | Max vehicle gross (kg) | Max trailer (kg) | Semi-trailer |
|---|---|---|---|---|
| B | current | 3 500 | 750 | no |
| C1 | current | 7 500 | 750 | no |
| C, D1, D2, D | current | – | 750 | no |
| BE | current | 3 500 | – | no |
| C1E | current | 7 500 | – | no |
| CE | current | – | – | **yes** |
| D1E, D2E | current | – | – | no |
| DE | current | – | – | **yes** |
| LEGACY_B2 | legacy | 3 500 | 750 | no |
| LEGACY_C, LEGACY_D, LEGACY_E | legacy | – | 750 | no |
| LEGACY_FB2 | legacy | 3 500 | – | no |
| LEGACY_FC | legacy | – | – | **yes** |
| LEGACY_FD, LEGACY_FE | legacy | – | – | no |

"–" means no limit. Motorcycle classes and legacy B1 (non-professional) are not seeded. Coverage of a vehicle: gross
weight within the limit; a tractor or semi-trailer combination needs a class that allows semi-trailers; a trailer's
weight within the trailer limit (unknown trailer weight → review). Classes can be added, corrected or deactivated by a
later migration; a deactivated class no longer accepts new records and turns eligibility into `NEEDS_REVIEW`.

### Affiliations

`ACTIVE` ⇄ `SUSPENDED` (with a reason) → `TERMINATED` (final, with a reason; end date set). One open (non-terminated)
affiliation per driver and organization; re-affiliating after termination creates a new record, so the history is kept.
The start may be up to one year ahead. The organization terminates; the driver resigns
(`POST /api/drivers/me/affiliations/{id}/resign`). Terminating ends that organization's active assignments of the driver.
The organization picks the driver through the shared user lookup (`GET /api/identity/user-lookup?organizationId=…`,
for callers holding `DRIVERS.AFFILIATION.MANAGE` there). It finds an active account by exact e-mail address or phone number.
The affiliation rules above are unchanged and still checked when the affiliation is created ([api/lookups.md](../api/lookups.md)).

### Assignments

`ACTIVE` → `ENDED` (ended on or after its start; end date = today) or `CANCELLED` (ended before it started). An active
assignment past its end date reads as `ENDED`. Rules on creation:

1. The assigning party is the caller as an individual (`USER`) or one of the caller's organizations (`ORGANIZATION`,
   with `DRIVERS.ASSIGNMENT.MANAGE` there, organization active).
2. The party must be the vehicle's **verified owner** or an **operator under an operating agreement in effect**
   (`Vehicles.Contracts.IVehicleDirectory`); otherwise 404. The vehicle must be `ACTIVE`.
3. An organization assigns only drivers with an open affiliation with it; an individual assigns only themself (an
   owner-driver).
4. The driver must not be **ineligible** for that vehicle and organization (section 5); otherwise
   `422 Assignment.DriverNotEligible` listing the blocking reason codes.
5. No start in the past; end ≥ start; the driver has no overlapping active assignment; a `PRIMARY` does not overlap
   another `PRIMARY` of the vehicle.

Ended by the assigning party or by the driver. Ownership of a vehicle is not driving it, and driving it is not carrier
responsibility: assignments say only who drives which vehicle. Which party contracts with a shipper is decided by future
modules.

#### An ACTIVE assignment is not a permission to drive

- Eligibility (section 5) is checked **when the assignment is created**, against the current date and the current
  driver, licence, affiliation and vehicle facts. It is not re-checked afterwards.
- Licence validity is checked **for today only**, not for the whole planned period: a licence expiring tomorrow allows
  an assignment that runs for a year.
- Later changes can make an existing assignment unsuitable without ending it: the licence expires; the affiliation is
  **suspended** (termination does end the organization's assignments); the vehicle is deactivated, sold or
  decommissioned; the operating agreement that made the assigning party an operator ends or changes. Vehicles does not
  notify Drivers of these changes.
- What does end assignments: the affiliation is terminated (that organization's assignments), the driver deactivates
  their profile or is suspended by a platform operator (all of them), or the assigning party or the driver ends it.
- Therefore **Shipments and Transport must call `IDriverEligibilityService` again at dispatch time** (and
  `IVehicleEligibilityService` for the vehicle). The assignment's `ACTIVE` status must never be the sole authorization
  to dispatch a driver.
- Expired assignments need no cleanup job: an `ACTIVE` assignment past its end date is read as `ENDED` in responses,
  filters and conflict checks, and its row is updated on the next change.

## 3. Authorization

The current user always comes from the access token. An organization id in a URL or body only **selects** one of the
caller's own memberships (from `IOrganizationDirectory`); it is never trusted on its own.

### Relations

- **Self**: the caller is the driver. Reads everything of their own and is the only one who records licences and
  documents, submits/withdraws licences, resigns, and (de)activates the profile.
- **Organization**: the caller is an active member of an organization the driver has an **open** affiliation with. What
  the caller may do follows from their roles there.
- No relation: **404** (driver ids cannot be probed). A relation without the permission: **403**. An organization that
  is not active can read but not change (**422** `Organization.NotActive`).
- `PLATFORM_ADMIN` gives **no** driver relation; platform operators only use `/api/platform/driver-verifications`, and
  cannot review their own licence or a driver affiliated with an organization they belong to
  (`403 Verification.ConflictOfInterest`).

### Role matrix (organization-scoped)

| Permission | OWNER | ADMIN | MANAGER | DISPATCHER | ACCOUNTANT | DRIVER | MEMBER |
|---|---|---|---|---|---|---|---|
| `DRIVERS.DRIVER.READ` (profile, eligibility) | ✓ | ✓ | ✓ | ✓ | ✓ | | |
| `DRIVERS.LICENSE.READ` (number masked) | ✓ | ✓ | ✓ | ✓ | | | |
| `DRIVERS.DOCUMENT.READ` (licence + health documents only) | ✓ | ✓ | ✓ | | | | |
| `DRIVERS.AFFILIATION.READ` | ✓ | ✓ | ✓ | ✓ | ✓ | | |
| `DRIVERS.AFFILIATION.MANAGE` | ✓ | ✓ | | | | | |
| `DRIVERS.ASSIGNMENT.READ` | ✓ | ✓ | ✓ | ✓ | ✓ | | |
| `DRIVERS.ASSIGNMENT.MANAGE` | ✓ | ✓ | ✓ | ✓ | | | |

A member with the DRIVER role has no access to *other* drivers; their own profile is reached as Self.

### Privacy

- Organizations see licence numbers **masked** (`••••••••5678`); the driver and platform reviewers see them in full.
- Organizations see only `DRIVING_LICENSE` and `HEALTH_CERTIFICATE` documents; `IDENTITY_CARD` and `OTHER` stay private
  to the driver (404 for anyone else).
- A profile's status reason is shown only to the driver. Names come from Identity; no other personal data is stored.
- Logs carry ids only: never licence numbers, names or document names. EF Core's "save failed" log is disabled for
  `DriversDbContext` because SQL Server's duplicate-key message would quote a licence number. Audit entries carry
  codes only.

## 4. Documents

Metadata only. A document is registered `PENDING_UPLOAD` with a server-generated storage key
(`drivers/{driverId}/documents/{documentId}`), which is never returned. No file is accepted, stored or claimed to
exist, and there is no upload endpoint. A licence record may reference one of the driver's `DRIVING_LICENSE` documents
that is not rejected or archived. Platform review covers the submitted data only.

## 5. Eligibility

`POST /api/drivers/{driverId}/eligibility-checks` (and `Drivers.Contracts.IDriverEligibilityService` for other modules,
which performs no caller authorization) returns `ELIGIBLE`, `INELIGIBLE` or `NEEDS_REVIEW` with reason codes:

| Code | Severity | When |
|---|---|---|
| `DRIVER_NOT_ACTIVE` | blocking | Driver inactive or suspended |
| `ACCOUNT_INACTIVE` | blocking | The Identity account is not active |
| `NO_VERIFIED_LICENSE` | blocking | No verified licence valid today |
| `LICENSE_EXPIRED` | blocking | The only verified licences have expired |
| `LICENSE_PENDING_VERIFICATION` | review | A licence awaits verification (context) |
| `VEHICLE_NOT_DRIVABLE` | blocking | The vehicle is a trailer only |
| `LICENSE_CLASS_INSUFFICIENT` | blocking | No valid licence covers the vehicle's gross weight / semi-trailer combination |
| `LICENSE_CLASS_NO_TRAILER` | blocking | No valid licence covers the trailer |
| `TRAILER_WEIGHT_UNKNOWN` | review | The trailer's weight is unknown |
| `LICENSE_CLASS_INACTIVE` | review | Only deactivated classes cover the vehicle |
| `NOT_AFFILIATED_WITH_ORGANIZATION` | blocking | No open affiliation with the organization |
| `AFFILIATION_SUSPENDED` | blocking | The affiliation is suspended |
| `AFFILIATION_NOT_STARTED` | blocking | The affiliation starts in the future |
| `DRIVER_MEMBERSHIP_INACTIVE` | blocking | Affiliated, but no longer an active DRIVER member |
| `ORGANIZATION_NOT_ACTIVE` | blocking | The organization is suspended or closed |
| `VEHICLE_NOT_FOUND` | blocking | The check names a vehicle that does not exist (public service only; the HTTP endpoint answers 404 first) |

Any blocking reason → `INELIGIBLE`; only review reasons → `NEEDS_REVIEW`; none → `ELIGIBLE`. Incomplete data never
silently passes. `IDriverEligibilityService.CheckAsync` returns null only for an unknown driver; an unknown vehicle is the
explicit blocking reason `VEHICLE_NOT_FOUND`, never an exception. Shipment matching and medical fitness are not
evaluated. The result is valid **at evaluation time** only (see "An ACTIVE assignment is not a permission to drive").

## 6. Concurrency and transactions

- Each use case commits once (`SaveChanges`): one transaction, including its audit entries, the assignments ended by a
  termination/suspension and the reminders rescheduled by a verification.
- `Driver.RowVersion` is bumped whenever a licence record or affiliation changes (`DriversUnitOfWork`), so a decision on
  a stale aggregate fails with **409** `Driver.ConcurrentModification` and writes nothing.
- **Lock rows** (`ConcurrencyLocks`, scopes `DRIVER`, `VEHICLE`, `LICENSE_NUMBER`) serialize decisions that read
  state outside the aggregate they change. Each such use case reads and touches its lock rows **before** reading the
  state it decides on. Of two concurrent decisions the second commit then fails on the row version (or, for a first lock
  row, on its primary key) → 409 `Driver.ConcurrentModification` with nothing written; and a decision that reads the lock
  after the other committed also reads that one's changes.
  - Creating an assignment locks the driver and the vehicle first, then reads the driver, affiliation and conflicting
    assignments.
  - Every use case that ends a driver's assignments (affiliation terminated, profile deactivated, driver suspended)
    locks the driver **first and always, even when no assignment is active**. Otherwise an assignment created at the
    same moment could commit unseen and survive for a driver who no longer holds it. Integration tests hold each side
    just before its commit and complete the other in between.
  - Submitting and verifying a licence lock its number (lock id = first 16 bytes of the SHA-256 of the normalized number;
    the number is not stored again).
- Filtered unique indexes back the assignment rules (one open-ended active assignment per driver; one open-ended active
  PRIMARY per vehicle). Licence-number ownership has no unique index: one driver legitimately holds several records with
  the same number.
- A second profile for the same account (unique `UserId`) → 409 `Driver.AlreadyRegistered`.

## 7. Licence-expiry reminders

Same pattern as Vehicles inspection reminders:

- Verifying a licence schedules one `LICENSE_EXPIRING` reminder, due **15 days** before the end of its last valid day
  (UTC), or immediately if that moment has passed. Licences without expiry and already-expired licences get none.
- Unique `(LicenseId, ReminderType)`: scheduling twice never creates a duplicate.
- A verified renewal supersedes the old record and **suppresses** its pending reminder (`SUPERSEDED`); a reminder whose
  licence already expired is suppressed (`EXPIRED`) rather than sent late.
- Retries: up to 5 attempts with back-off (`RecordFailedAttempt`), `MarkDispatched` is idempotent.
- **Nothing dispatches reminders yet**: they are persisted as `PENDING` only. `DriverLicenseExpiringIntegrationEvent`
  (`Drivers.Contracts`, event id = reminder id, no licence number) is the contract a future Notifications module will
  consume; it resolves the user's contact channels itself.

## 8. Known limitations

- **No file storage**: documents stay `PENDING_UPLOAD`; verification reviews data only.
- **No notification delivery**: reminders are persisted, never sent.
- **Licence-class limits need business confirmation**; there is no API to manage classes (migrations only).
- **Licence-number squatting by submission**: drafts reserve nothing, but a false *pending* claim blocks the real
  holder's submission until a platform reviewer rejects it. There is no dispute workflow beyond review.
- **ACTIVE assignments are not re-validated** after creation (section 2): dispatching modules must re-check eligibility.
  Licence validity is checked for the current day, not the assignment period.
- **Deadlock victims get 500, not 409** (platform-wide, not Drivers-specific). The database runs SQL Server's default
  locking READ COMMITTED. Under load, a request's plain read (for example loading the driver with its affiliations) can
  deadlock with another request's commit on the same rows; SQL Server rolls back the victim (error 1205). Nothing maps
  that error, so the client gets 500 instead of 409. No data is affected: the victim writes nothing, and the invariants
  hold (integration tests assert them under free-running races). Observed in Drivers and in the existing Vehicles
  agreement-verification race test. Fixing it needs a platform decision: enable `READ_COMMITTED_SNAPSHOT` on the
  database (readers then take no shared locks), and/or add a deadlock-retry execution strategy or a 1205 → 409 mapping
  in BuildingBlocks for all modules. Tracked as [TD-001](../architecture/technical-debt.md#td-001-sql-server-deadlocks-error-1205-surface-as-http-500).
- **Expired assignments/affiliations** are not swept by a job: an active assignment past its end date reads as
  `ENDED`, and its row is updated on the next change.
- **No medical-fitness, driving-hours or training checks**, no driver ratings.
- **No shipment matching**: eligibility is per driver/vehicle/organization only.
