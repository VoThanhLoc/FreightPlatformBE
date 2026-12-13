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
| POST | `…/{agreementId}/submit` | Draft to pending verification (rejects conflicts with active agreements) |
| POST | `…/{agreementId}/terminate` | `{ reason? }`, either party |
| GET | `/api/vehicle-operating-agreements` | Across vehicles: agreements the caller granted (`role=OWNER`) or holds (`role=OPERATOR`); filter `status` |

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
| POST | `…/vehicles/{vehicleId}/operating-agreements/{agreementId}/verify` · `…/reject` | Activate or reject |
| POST | `…/vehicles/{vehicleId}/inspections/{inspectionId}/approve` · `…/reject` | Approve (schedules the expiry reminder) or reject |

A user without the role gets 403. A reviewer who is party to the record gets `403 Verification.SelfVerification`, and a
rejection needs a reason (`400 Verification.ReasonRequired`).

## Typical errors

| Status | `errorCode` examples |
|---|---|
| 400 | `Vehicle.LicensePlateInvalid`, `Vehicle.PayloadCapacityInvalid`, `Vehicle.DimensionsInvalid`, `Vehicle.VehicleTypeUnknown`, `Party.TypeInvalid`, `Paging.Invalid` |
| 403 | `Vehicle.Forbidden`, `Vehicle.OwnerOrganizationNotAllowed`, `Verification.SelfVerification` |
| 404 | `Vehicle.NotFound`, `Ownership.NotFound`, `Agreement.NotFound`, `Inspection.NotFound`, `Document.NotFound`, `Party.NotFound` |
| 409 | `Vehicle.LicensePlateInUse`, `Vehicle.ConcurrentModification` (retry after re-reading) |
| 422 | Domain rules such as `Ownership.NotVerified`, `Agreement.Conflict`, `Agreement.OwnerChanged`, `Inspection.NumberAlreadyRecorded`, `Vehicle.Decommissioned`, `Vehicle.PartyNotActive` |
