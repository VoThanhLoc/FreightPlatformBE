# Vehicles API

All endpoints require a bearer access token; none is anonymous. Errors are RFC 7807 ProblemDetails with an `errorCode`, as
described in [error-handling.md](error-handling.md). Enum values are UPPER_SNAKE codes, dates are `yyyy-MM-dd`, instants
are ISO-8601 with offset, and weights are kg and dimensions metres (decimals). Collection endpoints take `page` (≥ 1)
and `pageSize` (1–100, default 20), and return `{ items, page, pageSize, totalCount, totalPages }`.

Access rules and the role matrix are in [business/vehicles.md, section 4](../business/vehicles.md#4-authorization). A
vehicle the caller is unrelated to is always **404**.

## Vehicles: `api/vehicles`

| Method | Route | Purpose | Success |
|---|---|---|---|
| POST | `/api/vehicles` | Register a vehicle plus its ownership claim (`ownerType` `USER` = caller, or `ORGANIZATION` + `ownerOrganizationId`) | 201 `VehicleDto` |
| GET | `/api/vehicles` | Vehicles the caller manages or operates; filters `status`, `licensePlate` (prefix, normalized), `vehicleType`, `bodyType` | 200 page of `VehicleSummaryDto` (`relation`: `MANAGER`/`OPERATOR`) |
| GET | `/api/vehicles/{vehicleId}` | Details, ownership status (`VERIFIED`/`PENDING_VERIFICATION`/`NOT_VERIFIED`), relation, permissions | 200 `VehicleDto` |
| PUT | `/api/vehicles/{vehicleId}` | Update the specification (the plate is immutable) | 200 `VehicleDto` |
| POST | `/api/vehicles/{vehicleId}/status` | `{ status }`: `ACTIVE`, `INACTIVE`, `DECOMMISSIONED` (final) | 200 `VehicleDto` |
| GET | `/api/vehicle-types` | Vehicle types (with compatible body codes) and body types | 200 |

### `VehicleDto.permissions`

Every response that returns a `VehicleDto` (the four rows above that say so) carries `permissions`. This is the
**current caller's** effective vehicle-wide permissions on **that vehicle**, as `VEHICLES.*` codes in catalogue order:

```json
{ "id": "…", "status": "ACTIVE", "ownershipStatus": "VERIFIED", "relation": "OPERATOR",
  "permissions": ["VEHICLES.VEHICLE.READ", "VEHICLES.AGREEMENT.READ"] }
```

- The API computes it for each response, from the caller's current memberships and the vehicle's current ownership and
  agreements. After a change the response is evaluated again, so it reflects the new state. It is never stored and is
  not a JWT claim. A value sent by a client is never read.
- It only helps a client decide which actions to show. The API still authorizes every request on its own (404 / 403 /
  422), so clients must handle those errors.
- The exact rules are in [business/vehicles.md, section 4](../business/vehicles.md#effective-permissions-in-vehicledto).
  In short:
  - Management codes appear only through the managing party, and only while that party is active.
  - An operator only ever gets read codes.
  - States the client can see in the DTO, such as `DECOMMISSIONED`, are not folded into the list.
- `VehicleSummaryDto` (the list) carries no permissions. Open the vehicle to read them.

## Ownership: `api/vehicles/{vehicleId}/ownerships`

| Method | Route | Purpose |
|---|---|---|
| GET | `…/ownerships` | Ownership history, newest first (managing party only) |
| GET | `…/ownerships/current` | The verified ownership (404 `Ownership.NoVerifiedOwner` when none) |
| POST | `…/ownerships` | Re-file the registering party's claim after a rejection or withdrawal: `{ ownershipStartDate, supportingDocumentId? }` |
| POST | `…/ownerships/transfers` | Request a transfer: `{ newOwnerType, newOwnerUserId?, newOwnerOrganizationId?, transferDate, supportingDocumentId? }` |
| POST | `…/ownerships/{ownershipId}/withdraw` | Withdraw a pending claim |

## Operating agreements

| Method | Route | Purpose |
|---|---|---|
| POST | `/api/vehicles/{vehicleId}/operating-agreements` | `{ agreementType, operatorType?, operatorUserId?, operatorOrganizationId?, startDate, endDate?, agreementDocumentId? }`; the owner side is always the verified owner |
| GET | `/api/vehicles/{vehicleId}/operating-agreements` | All agreements for the managing party, own agreements for an operator; filter `status` |
| GET | `/api/vehicles/{vehicleId}/operating-agreements/{agreementId}` | One agreement |
| GET | `…/{agreementId}/history` | The agreement's recorded history, oldest first; `page`, `pageSize` (see [Agreement history](#agreement-history)) |
| POST | `…/{agreementId}/submit` | Draft to pending verification (rejects conflicts with active agreements) |
| POST | `…/{agreementId}/terminate` | `{ reason? }`, either party |
| GET | `/api/vehicle-operating-agreements` | Across vehicles: agreements the caller granted (`role=OWNER`) or holds (`role=OPERATOR`); filter `status` |

**`canTerminate`.** Every `AgreementDto` carries `canTerminate`, computed for the **current caller**. It covers the
endpoints above, the terminate response, and the platform review queue and verify/reject responses.
- **True** exactly when `POST …/terminate` would be allowed:
  - the caller holds `VEHICLES.AGREEMENT.MANAGE` in the vehicle's current managing party, or else in the agreement's
    owner or operator party;
  - that party is active;
  - the vehicle is not decommissioned;
  - the status as of today is `DRAFT`, `PENDING_VERIFICATION` or `ACTIVE`.
- **Clients use it to show the Terminate action**, and must not derive termination from roles or
  `VehicleDto.permissions`.
- **Terminate still re-checks everything**, so a request sent anyway gets the usual 404, 403 or 422.

Rules and examples (previous owner after a transfer, platform reviewers): [business/vehicles.md](../business/vehicles.md#agreementdtocanterminate).

```json
{ "id": "…", "vehicleId": "…", "ownerType": "ORGANIZATION", "operatorType": "ORGANIZATION", "status": "ACTIVE", "…": "…", "canTerminate": true }
```

**Choosing the operator.** Clients find the operator's id with the party lookups, passing the vehicle as context:
- `GET /api/identity/user-lookup?vehicleId={vehicleId}&email=…` (or `&phoneNumber=…`) for a user;
- `GET /api/organization-directory?vehicleId={vehicleId}&search=…` for an organization.

Both are allowed exactly when agreement creation would be: 404 `Vehicle.NotFound`, 403 `Vehicle.Forbidden`, or
422 `Vehicle.PartyNotActive` otherwise. Creation still checks the operator again: one that is unknown, suspended or
closed by then gives 400 `Party.NotFound`. See [lookups.md](lookups.md).

**Errors, in the order they are checked.**
- **Submit:**
  1. 404 `Vehicle.NotFound` (no relation to the vehicle, whatever the agreement id).
  2. 403 `Vehicle.Forbidden` (no `VEHICLES.AGREEMENT.MANAGE` in the managing party).
  3. 422 `Vehicle.PartyNotActive`.
  4. 404 `Agreement.NotFound`.
  5. 422 `Vehicle.Decommissioned`.
  6. 422 `Agreement.OwnerChanged` (the agreement was granted by a previous owner: after a transfer only the new owner
     can call submit, and it cannot submit a draft it did not grant; the draft stays `DRAFT`, `submittedAt` stays null).
  7. 422 `Agreement.AlreadyEnded` (end date before today; an end date of today is accepted).
  8. 422 `Agreement.Conflict` (an `ACTIVE` agreement with incompatible rights overlaps).
  9. 422 `Agreement.NotDraft`.
- **Terminate:**
  1. 400 model validation (`reason` over 500 characters), before anything is loaded.
  2. 404 `Vehicle.NotFound`, or `Agreement.NotFound` for a caller related to the vehicle.
  3. 403 `Vehicle.Forbidden` (a party to the agreement or a relation to the vehicle, without the permission) or 404
     (no relation).
  4. 422 `Vehicle.PartyNotActive`.
  5. 422 `Vehicle.Decommissioned`.
  6. 422 `Agreement.NotTerminable` (`REJECTED`, `EXPIRED` or `TERMINATED` as of today).
  7. 422 `Agreement.ReasonInvalid` (control characters).
- **Vehicle agreement list:** 404 without any relation; 403 for a party to one of the vehicle's agreements (owner or
  operator side, including a previous owner after a transfer) that lacks `VEHICLES.AGREEMENT.READ`.
- **`GET /api/vehicle-operating-agreements`:**
  - 400 `Agreement.RoleInvalid` (only `OWNER` or `OPERATOR`, any case);
  - 400 `Agreement.StatusInvalid`;
  - 400 `Paging.Invalid` (page ≥ 1, page size 1–100, default 20);
  - newest first;
  - `status` is the status as of today, so `ACTIVE` excludes, and `EXPIRED` includes, active agreements past their end date.

### Agreement history

`GET /api/vehicles/{vehicleId}/operating-agreements/{agreementId}/history?page=1&pageSize=20` returns the audit events
recorded for one agreement. The platform equivalent is `GET /api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{agreementId}/history`.

```json
{
  "items": [
    { "id": "…", "action": "AGREEMENT_CREATED", "occurredAt": "2026-12-10T08:00:00+00:00", "actorUserId": "…", "reason": null },
    { "id": "…", "action": "AGREEMENT_SUBMITTED", "occurredAt": "2026-12-10T08:05:00+00:00", "actorUserId": "…", "reason": null },
    { "id": "…", "action": "AGREEMENT_VERIFIED", "occurredAt": "2026-12-11T09:00:00+00:00", "actorUserId": "…", "reason": null },
    { "id": "…", "action": "AGREEMENT_TERMINATED", "occurredAt": "2026-12-15T10:00:00+00:00", "actorUserId": "…", "reason": "Vehicle decommissioned." }
  ],
  "page": 1, "pageSize": 20, "totalCount": 4, "totalPages": 1
}
```

- **Events:** only `AGREEMENT_CREATED`, `AGREEMENT_SUBMITTED`, `AGREEMENT_VERIFIED`, `AGREEMENT_REJECTED` and
  `AGREEMENT_TERMINATED` entries of that agreement. Other entries of the vehicle (status changes, ownership, inspections,
  documents) and other agreements' entries are never included. Clients should show unknown action codes generically.
- **Fields:** `actorUserId` is the user who acted (no name). `reason` is set only on `AGREEMENT_TERMINATED`, as recorded
  (null when none was given, `Vehicle decommissioned.` for terminations by decommissioning). Raw audit details are not
  exposed.
- **Not events:** the rejection reason and expiry are agreement facts; read them from the agreement (`rejectionReason`,
  `status`, `endDate`). Expiry is never recorded as an event.
- **Older history:** entries are not backfilled. Before termination auditing was completed, a manual termination was
  recorded without its reason, and a termination by decommissioning was not recorded at all; the agreement's
  `terminatedAt` and `terminationReason` remain the reference for those.
- **Order and paging:** oldest first (`occurredAt`, then `id`); page ≥ 1, page size 1–100, default 20. An agreement has
  at most four lifecycle events.
- **Access (party route):** exactly as `GET …/{agreementId}`: the managing party, or the agreement's owner or operator
  party (including a previous owner after a transfer), with `VEHICLES.AGREEMENT.READ`. Errors, in order: 400
  `Paging.Invalid`; 404 `Vehicle.NotFound` (unknown vehicle or no relation) or `Agreement.NotFound` (caller related to the
  vehicle; also when the agreement belongs to another vehicle); 403 `Vehicle.Forbidden` (related or a party, without the
  permission). `PLATFORM_ADMIN` grants nothing on this route.
- **Access (platform route):** `PLATFORM_ADMIN` only, no relation needed, any status; 400 `Paging.Invalid`, then
  404 `Vehicle.NotFound` / `Agreement.NotFound` as for the agreement review detail.

## Documents (metadata only): `api/vehicles/{vehicleId}/documents`

| Method | Route | Purpose |
|---|---|---|
| POST | `…/documents` | `{ documentType, originalFileName, contentType, fileSize, issuedAt?, expiresAt? }`, registered as `PENDING_UPLOAD` |
| GET | `…/documents` | Filters `type`, `status`; operators see road documents only |
| GET | `…/documents/{documentId}` | One document's metadata |

There is no upload endpoint, because no storage is integrated. The storage key is never returned.

## Inspections: `api/vehicles/{vehicleId}/inspections`

| Method | Route | Purpose |
|---|---|---|
| POST | `…/inspections` | `{ inspectionNumber, inspectionCenter?, inspectedAt, status: PASSED/FAILED, validFrom?, expiresAt?, documentId? }`, recorded as `DRAFT` |
| GET | `…/inspections` | History, newest first; `isCurrentlyValid` per record |
| GET | `…/inspections/current` | Latest approved inspection, `isValid`, `daysUntilExpiry` (404 `Inspection.NoneApproved` when none) |
| POST | `…/inspections/{inspectionId}/submit` | Draft to pending verification |

## Eligibility

`POST /api/vehicles/{vehicleId}/eligibility-checks` takes the following body:

```json
{ "vehicleTypeCodes": ["TRUCK"], "bodyTypeCodes": ["BOX"], "minPayloadCapacity": 5000, "maxGrossWeight": 16000,
  "minVolume": 30, "requiresTrailer": false, "trailerTypes": [], "requiredSpecialVehicleType": null,
  "operatorType": "ORGANIZATION", "operatorId": "…" }
```

All fields are optional. The response is `{ vehicleId, outcome: ELIGIBLE|INELIGIBLE|NEEDS_REVIEW, reasons: [{ code,
severity: BLOCKING|REVIEW, message }], evaluatedAt }`.

## Platform verification: `api/platform/vehicle-verifications` (global `PLATFORM_ADMIN` only)

| Method | Route | Purpose |
|---|---|---|
| GET | `…/ownerships` · `…/operating-agreements` · `…/inspections` | Queues of pending records, oldest first, with vehicle code and plate |
| POST | `…/vehicles/{vehicleId}/ownerships/{ownershipId}/verify` · `…/reject` | Verify (ends the previous ownership on a transfer) or reject `{ reason }` |
| GET | `…/vehicles/{vehicleId}/operating-agreements/{agreementId}` | One agreement for review, in the queue entry's shape `{ vehicleId, vehicleCode, licensePlate, item, canReview }`, in any status (also to confirm a verify or reject outcome). No relation to the vehicle or agreement needed. `404 Vehicle.NotFound` / `404 Agreement.NotFound` (also when the agreement belongs to another vehicle) |
| GET | `…/vehicles/{vehicleId}/operating-agreements/{agreementId}/history` | The agreement's recorded history, as [Agreement history](#agreement-history). No relation needed. `404 Vehicle.NotFound` / `404 Agreement.NotFound` as for the detail |
| POST | `…/vehicles/{vehicleId}/operating-agreements/{agreementId}/verify` · `…/reject` | Activate or reject |
| POST | `…/vehicles/{vehicleId}/inspections/{inspectionId}/approve` · `…/reject` | Approve (schedules the expiry reminder) or reject |

A user without the role gets 403. A reviewer who is party to the record gets `403 Verification.SelfVerification`, and a
rejection needs a reason (`400 Verification.ReasonRequired`).

Agreement queue entries and the agreement review detail carry `canReview`, computed for the signed-in reviewer with the
same rule verify and reject enforce: false when the reviewer created the agreement or is (or is an active member of an
organization that is) its owner or operator party. It does not look at the status: offer verify and reject only when
`item.status` is `PENDING_VERIFICATION` and `canReview` is true. It is informational; verify and reject still check
everything and answer `403 Verification.SelfVerification` or `422` domain errors as before.

## Typical errors

| Status | `errorCode` examples |
|---|---|
| 400 | `Vehicle.LicensePlateInvalid`, `Vehicle.PayloadCapacityInvalid`, `Vehicle.DimensionsInvalid`, `Vehicle.VehicleTypeUnknown`, `Party.TypeInvalid`, `Party.NotFound` (unknown or inactive party in a request), `Paging.Invalid` |
| 403 | `Vehicle.Forbidden`, `Vehicle.OwnerOrganizationNotAllowed`, `Verification.SelfVerification` |
| 404 | `Vehicle.NotFound`, `Ownership.NotFound`, `Agreement.NotFound`, `Inspection.NotFound`, `Document.NotFound` |
| 409 | `Vehicle.LicensePlateInUse`, `Vehicle.ConcurrentModification` (retry after re-reading) |
| 422 | Domain rules such as `Ownership.NotVerified`, `Agreement.Conflict`, `Agreement.OwnerChanged`, `Inspection.NumberAlreadyRecorded`, `Vehicle.Decommissioned`, `Vehicle.PartyNotActive` |
