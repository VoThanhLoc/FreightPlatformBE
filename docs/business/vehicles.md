# Vehicles module

The Vehicles module (BE-07) keeps the vehicle register of the marketplace: vehicles and their specifications, who **owns**
them, who may **operate** them, their documents and inspection history, and whether a vehicle is **eligible** for a job.

It does not assign drivers, match shipments, or decide who contracts with a shipper. Those belong to Drivers, Shipments,
Quotations and Transport, which are not implemented yet.

Code: `src/Modules/Vehicles` (Domain, Application, Infrastructure, Contracts). API: [api/vehicles.md](../api/vehicles.md).
Schema: [database README, section 12](../database/README.md#12-vehicles-schema).

## 1. Ownership, operation and carrier responsibility

Three different relationships are kept apart on purpose:

| Concept | Meaning | Where it lives |
|---|---|---|
| **Ownership** | Who legally owns the vehicle: a user (individual owner) or an organization. | `VehicleOwnership`, verified by a platform operator |
| **Operation** | Who may run the vehicle commercially (lease, affiliation, owner-operated, service contract). The owner grants it. | `VehicleOperatingAgreement`, verified by a platform operator |
| **Carrier contracting responsibility** | Who is contractually responsible to a shipper for a particular job. | Not in this module: future Quotations/Contracts/Transport |

- An operator gains **no ownership rights** from an agreement. It cannot transfer the vehicle, see ownership proof or
  create agreements.
- The owner is not automatically the carrier. Being the operator does not make a party the contracting carrier of a
  future quotation either.
- Neither the owner nor the operator is stored on the `Vehicles` row. Both are derived from the verified ownership and the
  agreements in effect. The current driver is not stored on the vehicle either (driver assignment is out of scope).

## 2. Domain model

| Aggregate / entity | Notes |
|---|---|
| `Vehicle` (aggregate root) | Code `VEH-…`, normalized licence plate, type/body type, specification, status, row version. Owns its ownerships, operating agreements and inspections, so their invariants are checked against the whole history in one transaction. |
| `VehicleOwnership` | `USER` or `ORGANIZATION` owner (exactly one id column set). Claim type `REGISTRATION` or `TRANSFER`. Inclusive start/end dates. Status `PENDING_VERIFICATION`, `VERIFIED`, `REJECTED`, `CANCELLED` or `ENDED`. |
| `VehicleOperatingAgreement` | Owner party (copied from the verified ownership, never from the request), operator party, type, inclusive dates, status, verification and termination fields, row version. |
| `VehicleInspection` | One record per inspection, never overwritten: number, centre, inspected-at, `PASSED`/`FAILED`, validity window (passed only), verification status `DRAFT`, `PENDING_VERIFICATION`, `APPROVED` or `REJECTED`. |
| `VehicleDocument` (aggregate root) | Metadata only: type, storage key, file name, content type, size, issue/expiry dates, status, verification fields. |
| `InspectionExpiryReminder` | A scheduled reminder, kept apart from vehicle state (section 6). |
| `VehicleType`, `VehicleBodyType`, `VehicleTypeBodyType` | Configurable master data (section 3). |
| `VehicleAuditEntry` | Append-only trail of every change and review, written in the same transaction as the change. |

### Vehicle

- **Licence plate.** The plate is normalized: upper-cased, with spaces, `-`, `.` and `_` removed. It must have 4–12 letters
  and digits, with at least one of each, so `51C-123.45` and `51c 12345` are the same plate. A plate is unique among
  vehicles that are not decommissioned (filtered unique index). It cannot be changed after registration.
- **Specification.**
  - Units: weights in kg, at most 500 000. Length at most 50 m, width and height at most 10 m. Two decimals.
  - Storage: everything is `decimal`, never floating point.
  - Weight: payload ≤ design gross weight.
  - Volume: optional, ≤ L×W×H.
  - Trailer: trailer type and trailer gross weight are required exactly when `HasTrailer` is set.
  - Manufacture year: from 1950 to next year.
  - Transmission type and special vehicle type (oversize/overweight, hazardous goods, vehicle carrier, livestock, other)
    are optional.
- **Classification.** The type must be active. The body type must be active and compatible with the type. A type that does
  not require a body (tractor, other) may have none. A trailer is allowed only on types that support one.
- **Status.**
  - `ACTIVE` ⇄ `INACTIVE`.
  - `DECOMMISSIONED` is final. It withdraws the pending ownership claim, terminates draft, pending and active agreements,
    and suppresses inspection reminders. Afterwards the plate can be registered again.
  - `ACTIVE` alone never makes a vehicle eligible (section 5).

### Ownership lifecycle

```
register vehicle ──► REGISTRATION claim (PENDING_VERIFICATION) ──verify──► VERIFIED ──transfer verified──► ENDED
                                    │                          └─reject─► REJECTED (re-claim allowed)
                                    └─withdraw─► CANCELLED
VERIFIED owner ──request transfer──► TRANSFER claim (PENDING_VERIFICATION) ──verify──► VERIFIED (old one ENDED the day before)
```

- **Registration.** Registering a vehicle always files a registration claim. It is filed for the caller (`USER`), or for an
  organization in which the caller holds `VEHICLES.OWNERSHIP.MANAGE`. A client cannot name another user as owner.
- **One at a time.** A vehicle has at most one pending claim and at most one verified owner. Partial unique indexes enforce
  this even under concurrency.
- **Before verification.**
  - The registering party manages the vehicle (it is the "managing party") but holds no verified ownership.
  - Until ownership is verified, every claim is for that same party.
- **Transfers.**
  - The new owner must be an existing active user or an active organization. This is checked through the Identity and
    Organizations contracts.
  - Start dates cannot be in the future, and periods cannot overlap.
  - The transferee gets **no access** until a platform operator verifies the transfer. On verification the previous
    ownership is `ENDED` the day before the new one starts. History is never deleted.

### Operating agreement lifecycle

`DRAFT` → submit → `PENDING_VERIFICATION` → platform verify → `ACTIVE` (or `REJECTED`). An `ACTIVE` agreement becomes
`EXPIRED` after its end date. Either party can terminate a `DRAFT`, `PENDING_VERIFICATION` or `ACTIVE` agreement, which
then becomes `TERMINATED`.

**Expiry** uses the UTC calendar date and an inclusive end date: an agreement ending today is still `ACTIVE` today and
`EXPIRED` from tomorrow. An agreement without an end date never expires. Only `ACTIVE` agreements expire; `DRAFT` and
`PENDING_VERIFICATION` keep their status (submit and verify refuse them with `Agreement.AlreadyEnded`).

- **Computed on read.** Every response and every status filter (including the SQL ones) reports an `ACTIVE` agreement
  past its end date as `EXPIRED` immediately, whatever the stored status.
- **Persisted on the next successful change of the vehicle.** Every change of the vehicle aggregate first stores
  `EXPIRED` for all its lapsed `ACTIVE` agreements, in the same transaction. That covers vehicle updates and status
  changes (including decommissioning, which therefore stores lapsed agreements as `EXPIRED` and terminates only those
  still in effect), ownership claims, transfers, withdrawals and reviews, agreement creation, submission, review and
  termination, and inspections. A change that is refused saves nothing, expiry included.
- **No background job.** A vehicle that is never changed again keeps its lapsed agreements stored as `ACTIVE` (still
  reported `EXPIRED`). Expiry writes no audit entry.

| Type | Rights | Notes |
|---|---|---|
| `OWNER_OPERATED` | exclusive | The operator is the verified owner (operator fields omitted) |
| `LEASE` | exclusive | |
| `AFFILIATION` | exclusive | e.g. a vehicle affiliated to a transport company |
| `SERVICE_CONTRACT` | non-exclusive | May coexist with other service contracts |

Rules:

- **Verified owner required.** An agreement can only be created once ownership is verified. The owner side is the verified
  owner at creation time.
- **Owner change.** Submitting and verifying an agreement both check that its owner is still the verified owner
  (`422 Agreement.OwnerChanged`), so a draft granted before a transfer never reaches the review queue and stays `DRAFT`. After a verified transfer, agreements
  granted by the previous owner stay on record (either party may still terminate them) but **authorize nothing**: their
  operator loses access to the vehicle, and eligibility blocks with `NO_ACTIVE_OPERATING_AGREEMENT` plus
  `OPERATING_AGREEMENT_OWNER_CHANGED` until the new owner creates its own agreement. Such an agreement still counts as a
  conflict for a new exclusive agreement over the same period, so the new owner terminates it first.
- **Dates.** The end date must be on or after the start date, and the start date cannot precede the ownership start.
- **Conflicts.**
  - Two agreements whose periods overlap conflict unless both are non-exclusive.
  - Submit and verify both reject a conflict with an `ACTIVE` agreement.
  - The vehicle row version serializes concurrent verifications, so two conflicting pending agreements verified at the
    same moment cannot both become active (integration test).
- **Verification fields.** `VerifiedAt` and `VerifiedByUserId` are set only by the platform verification use case, from the
  clock and the access token. No request DTO carries them. Both verify and reject set them, so on a rejected agreement
  they record the rejecting reviewer.
- **Actors.** The agreement records who created it (`CreatedByUserId`), who reviewed it (`VerifiedByUserId`) and who
  terminated it (`TerminatedByUserId`; for a termination by decommissioning, the user who changed the vehicle's status).
  These columns are the source for the actor ids in `AgreementDto`; expiry has no actor. Who submitted it is recorded only
  in the audit log, which the agreement history API exposes. Actors are user ids; names are never stored by Vehicles.

### Inspections

- **History.** Every inspection is a new record, and earlier records are never changed. An inspection number can be
  recorded once per vehicle unless the earlier record was rejected.
- **Validation.**
  - The inspection date cannot be in the future.
  - A `PASSED` record needs `ValidFrom` (not before the inspection's UTC day) and `ExpiresAt` (after `ValidFrom`).
  - A `FAILED` record has no validity window.
  - **No legal inspection period is hard-coded.** Expiry always comes from the record, and a platform operator verifies it.
- **Lifecycle.** `DRAFT` → submit → `PENDING_VERIFICATION` → platform approve / reject.
- **Current inspection.** This is the latest **approved** record by inspection date. It is *valid* only when it is a pass
  and now is within `[ValidFrom, ExpiresAt)`. Expired, failed, pending or rejected records never count as valid.

### Documents

- **Metadata only.**
  - No file storage abstraction exists in the codebase yet, so the module persists metadata and a storage key
    (`vehicles/{vehicleId}/documents/{documentId}`).
  - Documents stay `PENDING_UPLOAD`. **No file is accepted, stored or claimed to exist.**
  - The domain models upload, submit, verify, reject and archive, but submit requires an uploaded file, so no
    submit endpoint is exposed.
- **Types.** `VEHICLE_REGISTRATION`, `VEHICLE_INSURANCE`, `OWNERSHIP_PROOF`, `OPERATING_AGREEMENT`,
  `INSPECTION_CERTIFICATE` and `OTHER`. Allowed formats are PDF, JPEG and PNG, up to 20 MB.
- **References.** Ownership claims, agreements and inspections may reference a document of the same vehicle and of a
  suitable type.

## 3. Master data

The types below are seeded by the migration with fixed ids. They are starting examples, not a legal classification.
Vehicle types and body types each have `IsActive`, `SortOrder`, and a compatibility table between them. Adding a type,
deactivating one or changing compatibility is a data change. It needs no code change, but there is **no management API
yet**: that is a later platform-operator task. Deactivating a type does not break existing vehicles. Eligibility then
reports `VEHICLE_TYPE_INACTIVE` or `BODY_TYPE_INACTIVE` for review.

| Vehicle type | Requires body | Trailer | Compatible bodies |
|---|---|---|---|
| `TRUCK` | yes | yes | all except `CONTAINER` |
| `TRACTOR` | no | yes | none (the trailer carries the body) |
| `TRAILER` | yes | no | all |
| `VAN` | yes | no | `BOX`, `REFRIGERATED`, `OTHER` |
| `PICKUP` | yes | no | `FLATBED`, `BOX`, `OTHER` |
| `OTHER` | no | yes | all |

Body types: `CONTAINER`, `FLATBED`, `BOX`, `REFRIGERATED`, `TANKER`, `DUMP`, `CURTAIN_SIDE`, `OTHER`.

## 4. Authorization

Every endpoint requires authentication, and every vehicle operation re-derives the caller's relation to that vehicle from
its data. Routes and bodies are never trusted:

- **Manager.** The caller is, or holds an active membership in, the managing party (the verified owner, or the registering
  party until verification). The permissions come from the matrix below.
- **Operator.** The caller is, or belongs to, the operator of an `ACTIVE` agreement in effect today that was granted by
  the current verified owner (`Vehicle.AuthorizedAgreementsOn`).
- **Unrelated.** Every vehicle endpoint returns **404**, so the vehicle's existence is not disclosed. A related caller
  lacking the permission gets **403**. A suspended or closed managing organization can still be read, but changes get
  `422 Vehicle.PartyNotActive`.

Organization roles map to Vehicles permissions (`VehicleRolePolicy`; an individual owner has all of them for their own
vehicles):

| Role | VEHICLE.READ | VEHICLE.MANAGE | DOCUMENT.READ | OWNERSHIP.MANAGE | AGREEMENT.READ | AGREEMENT.MANAGE |
|---|---|---|---|---|---|---|
| OWNER | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| ADMIN | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| MANAGER | ✓ | ✓ | ✓ | – | ✓ | – |
| DISPATCHER | ✓ | – | – | – | ✓ | – |
| ACCOUNTANT | ✓ | – | – | – | ✓ | – |
| DRIVER | – | – | – | – | – | – |
| MEMBER | – | – | – | – | – | – |

The permissions are named `VEHICLES.<permission>`. What each operation needs:

| Operation | Manager needs | Operator may? |
|---|---|---|
| Read vehicle, inspections, current ownership, eligibility | VEHICLE.READ | yes, with VEHICLE.READ in the operating organization |
| Update specification, change status (not decommission), documents, inspections | VEHICLE.MANAGE | no |
| Decommission, ownership claim / transfer / withdraw | OWNERSHIP.MANAGE | no |
| Ownership history | VEHICLE.READ | no |
| Read documents | DOCUMENT.READ (all types) | DOCUMENT.READ, only `VEHICLE_REGISTRATION`, `VEHICLE_INSURANCE`, `INSPECTION_CERTIFICATE`; others 404 |
| Create / submit agreements | AGREEMENT.MANAGE | no |
| Look up an operator (`user-lookup` / `organization-directory` with `vehicleId`, [api/lookups.md](../api/lookups.md)) | AGREEMENT.MANAGE, same check as creation | no |
| Read agreements | AGREEMENT.READ (all) | AGREEMENT.READ, own agreements only |
| Terminate an agreement | AGREEMENT.MANAGE | yes, AGREEMENT.MANAGE in the operator party (the agreement's owner party may too, also after a transfer; see `canTerminate` below) |
| Verify / reject ownership, agreements, inspections | – | – (global `PLATFORM_ADMIN` only) |

### Effective permissions in VehicleDto

`VehicleDto.permissions` tells clients which vehicle-wide permissions the **current caller** holds on **that vehicle**.
`VehicleAccess.EffectivePermissions()` computes it from the same evaluation the use cases use (`VehicleAccess.Evaluate`
over the loaded aggregate and the caller's grants):

| Permission | Listed when |
|---|---|
| VEHICLE.READ, DOCUMENT.READ, AGREEMENT.READ | held through the managing party **or** an operator party (`CanRead`) |
| VEHICLE.MANAGE, OWNERSHIP.MANAGE, AGREEMENT.MANAGE | held through the managing party **and** that party is active (`RequireManagerChange` passes) |

- **Per caller, per vehicle, per response.**
  - The list is computed on every `GET`, `POST /api/vehicles`, `PUT` and `POST …/status` response.
  - After a change, access is evaluated again on the changed aggregate.
  - It is never persisted and never put into a JWT, and client-supplied values are never read.
  - A caller with no relation to the vehicle gets an empty list. In practice that caller gets a 404 and no DTO at all.
- **Informational only.** It decides which actions a client offers. Backend authorization stays authoritative: every use
  case still runs its own `RequireRead`, `RequireManagerChange`, agreement-party or document-type check.
- **What it does not represent:**
  - **Agreement termination by an operator or a previous owner:** decided per agreement and reported as
    `AgreementDto.canTerminate` (below). It is never listed as vehicle-wide `AGREEMENT.MANAGE`.
  - **Ownership history:** managing party only. Use `relation == MANAGER`, which means the managing party grants
    `VEHICLE.READ`.
  - **Visible documents and agreements:** an operator's `DOCUMENT.READ` and `AGREEMENT.READ` cover only the documents
    and agreements the existing endpoints return to it.
  - **Domain state:** a decommissioned vehicle keeps its permissions, but every change returns 422
    `Vehicle.Decommissioned`. A pending registration claimant holds the management permissions, but creating an
    agreement returns 422 `Agreement.OwnershipNotVerified` until ownership is verified. Clients read these states from
    `status` and `ownershipStatus`.

### `AgreementDto.canTerminate`

Each agreement in a response carries `canTerminate`. It tells clients whether the **current caller** can terminate
**that agreement** now. Clients must use it, and must not infer termination from role names, memberships or
`VehicleDto.permissions`. `AgreementTermination` (Vehicles.Application) computes it with the same rule the terminate
use case runs, checking these conditions in order:

1. **The party the caller acts through:**
   - the vehicle's **current managing party**, when the caller holds `AGREEMENT.MANAGE` there;
   - otherwise the agreement's **owner party**, then its **operator party**, the first where the caller holds
     `AGREEMENT.MANAGE` (OWNER or ADMIN of an organization, or the user themself for an individual party).

   The managing party takes precedence, as it does in the terminate use case. If it holds the permission but is
   inactive, the result is false even when the caller is also an active operator. No party: false.
2. That party is **active**: a suspended or closed organization gives false.
3. The vehicle is **not decommissioned**.
4. The agreement's status **as of today** is `DRAFT`, `PENDING_VERIFICATION` or `ACTIVE`. `REJECTED`, `EXPIRED` (including
   an active agreement past its end date) and `TERMINATED` give false.

What this means in practice:
- **Previous owner after a transfer.** It stays the agreement's owner party, so it may still terminate its old
  agreements. This is the manual clean-up the business decided on. It gains **no** access to the vehicle.
- **New managing party.** It may terminate agreements its predecessor granted.
- **Platform reviewers.** `PLATFORM_ADMIN` grants nothing here. In the review queue and the verify/reject responses the
  flag is computed for the reviewer with the same party rule, so it is false unless the reviewer happens to be an
  authorized party.

**Where it appears.** The flag is computed per request on every response that carries an `AgreementDto`:
- create, submit and terminate;
- agreement detail, the vehicle's agreement list and `GET /api/vehicle-operating-agreements`;
- the platform review queue, and the verify and reject responses.

**Cost.** Per-vehicle endpoints compute it on the aggregate they already loaded. The cross-vehicle listings get the
vehicle's managing party and status from the **same SQL query** as the page, so there is no query per agreement; an
integration test checks the command count.

**Informational only.** The terminate endpoint re-checks everything, and the reason text is validated only there. A
request sent anyway gets the usual 404 / 403 / 422.
- **Situations:**
  - **Suspended or closed managing organization:** read codes only.
  - **Pending transfer claimant:** no relation (404) until verification. After a verified transfer, the previous owner
    and the operators it had granted get 404.
  - **`PLATFORM_ADMIN`:** adds nothing.

Platform verification:

- Verification endpoints are restricted to the global `PLATFORM_ADMIN` role, which is read from the database on every
  request.
- A reviewer may not review a record they requested or created, nor one in which they, or an organization they belong to,
  are the owner, the current owner or the operator (`403 Verification.SelfVerification`).
- `PLATFORM_ADMIN` grants **no** access to vehicles through the party endpoints.
- Shippers and warehouse operators have no relation to a vehicle, so they cannot see its registration, ownership proof or
  inspection documents. They get 404.

Every change and review writes a `VehicleAuditEntry` with the actor, the action, the target id and a short detail.
The detail never contains file contents. An `AGREEMENT_TERMINATED` entry's detail is the termination reason as stored
(none when no reason was given). Decommissioning writes, besides `VEHICLE_STATUS_CHANGED`, one `AGREEMENT_TERMINATED`
entry per agreement it terminated, with the detail `Vehicle decommissioned.`; agreements already expired get none.

## 5. Eligibility

`IVehicleEligibilityService` (in `Vehicles.Contracts`) is the public contract that future Shipments and Transport modules
will call. It is also available over HTTP, for the vehicle's managers and operators, as
`POST /api/vehicles/{id}/eligibility-checks`.

The service performs **no caller authorization**, so a calling module must authorize first. Malformed requirements
throw `ArgumentException`. The result is `ELIGIBLE`, `INELIGIBLE` (at least one blocking reason) or `NEEDS_REVIEW` (review
reasons only). Every reason has a code, a severity and a message. Missing verified ownership, a missing owner-authorized
agreement and a missing valid inspection always block; the "pending" and "previous owner" codes are review-level context
*added next to* the blocking reason (for example `INSPECTION_EXPIRED` + `INSPECTION_PENDING_VERIFICATION`), never instead of
it. `NEEDS_REVIEW` therefore only arises from inactive master data or an unknown volume.

| Area | Blocking | Review |
|---|---|---|
| Status / master data | `VEHICLE_NOT_ACTIVE` | `VEHICLE_TYPE_INACTIVE`, `BODY_TYPE_INACTIVE` |
| Ownership | `OWNERSHIP_NOT_VERIFIED` | `OWNERSHIP_PENDING_VERIFICATION` (with the block) |
| Operation | `NO_ACTIVE_OPERATING_AGREEMENT` (none granted by the current verified owner is in effect), `OPERATOR_NOT_AUTHORIZED` (requested operator has no such agreement) | `OPERATING_AGREEMENT_PENDING_VERIFICATION`, `OPERATING_AGREEMENT_OWNER_CHANGED` |
| Inspection | `NO_APPROVED_INSPECTION`, `INSPECTION_FAILED`, `INSPECTION_EXPIRED`, `INSPECTION_NOT_YET_VALID` | `INSPECTION_PENDING_VERIFICATION` (with the block) |
| Requirements | `VEHICLE_TYPE_NOT_ACCEPTED`, `BODY_TYPE_NOT_ACCEPTED`, `PAYLOAD_CAPACITY_INSUFFICIENT`, `GROSS_WEIGHT_EXCEEDS_LIMIT` (vehicle + trailer gross), `VOLUME_INSUFFICIENT`, `TRAILER_REQUIRED`, `TRAILER_TYPE_NOT_ACCEPTED`, `SPECIAL_VEHICLE_TYPE_REQUIRED` | `VOLUME_UNKNOWN` |

All reasons are returned together. Driver licence
eligibility and shipment matching are not part of this module.

## 6. Inspection expiry reminders

The business rule is that the vehicle owner is notified 15 days before the current inspection expires.

- **Scheduling.**
  - When a platform operator approves a **passed, unexpired** inspection, an `InspectionExpiryReminder` is created in the
    same transaction.
  - It is due at `max(now, ExpiresAt − 15 days)`, so an inspection expiring in fewer than 15 days is due immediately.
    The reminder carries the real number of days left, so the message is never misleading.
  - An already expired inspection gets **no** reminder.
- **Idempotency.** There is one reminder per inspection and reminder type (unique index). The integration event's
  `EventId` is the reminder id, so a consumer can de-duplicate redeliveries.
- **Supersession.**
  - When a newer inspection is approved, the pending reminders of older ones are `SUPPRESSED` (`SUPERSEDED`).
  - Decommissioning suppresses them all (`VEHICLE_DECOMMISSIONED`).
  - Before dispatching, a reminder is re-evaluated: it is suppressed if its inspection is no longer current or has
    expired.
- **Retries.** A failed attempt reschedules with exponential back-off: 1, 2, 4… minutes, capped at 6 hours. After 5
  attempts the reminder is `FAILED`. Marking a reminder dispatched twice is a no-op.
- **Separate state.** Reminders are separate from vehicle state, and queries never create or send them.
- **Contract.** `Vehicles.Contracts.VehicleInspectionExpiringIntegrationEvent` (`vehicles.inspection-expiring`) names the
  vehicle, plate, inspection, expiry, days left and the owner *at dispatch time* (`OwnerType`/`OwnerId`).

**Not implemented yet:** there is no outbox, no background dispatcher and no Notifications module. Reminders are
persisted as `PENDING` but **nothing is published and nobody is notified**. The future Notifications module, or a hosted
dispatcher in Vehicles, will:

1. read pending reminders whose `DueAt` / `NextAttemptAt` has passed;
2. re-evaluate them;
3. publish the event;
4. record success or failure.

The consumer will resolve the owner's contact details through Identity or Organizations contracts.

## 7. Known limitations

- **No file storage.** Documents are metadata only and stay `PENDING_UPLOAD`. Upload, document submission and document
  verification need a storage provider and endpoints.
- **Verification is a data review.** Platform operators review the submitted data and the document *references*. They
  cannot open files yet, and no registry (vehicle registration authority, inspection centres) is integrated.
- **No reminder delivery** (section 6).
- **No master-data API.** Types and compatibility change only through data migrations for now.
- **Plate squatting.** A plate is reserved from registration, before ownership is verified. A rejected or withdrawn claim
  keeps the vehicle record, and with it the plate, until it is decommissioned. Operators should watch for disputed plates.
  A dispute process (platform decommission or reassignment) is future work.
- **Lazy expiry.** Agreements past their end date are reported `EXPIRED` immediately but persisted as such only on the
  next successful change of the vehicle (see the operating agreement lifecycle). Vehicles decommissioned before this
  rule covered decommissioning may still store lapsed agreements as `ACTIVE`; reads report them correctly.
- **Whole-history loading.** The aggregate loads its full history on every change. This is fine for realistic history
  sizes, but archiving may be needed at scale.
- **Out of scope.** Driver licence eligibility, driver assignment and shipment matching.
