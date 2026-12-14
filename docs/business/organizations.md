# Organizations

The Organizations module (BE-06) models the companies that use FreightPlatform: shippers, transport companies, warehouse
operators. It also models the people who act for them. Users themselves are Identity accounts. This module only references them by `UserId`.

API: [docs/api/organizations.md](../api/organizations.md). Tables: [docs/database/README.md](../database/README.md#11-organizations-schema).
Module boundaries: [docs/architecture/modules.md](../architecture/modules.md).

## 1. Domain model

| Concept | Aggregate | Notes |
|---|---|---|
| `Organization` | **root** | Code, name, type, tax code, e-mail, phone, status, creator, timestamps. Contains its roles, members and member roles. |
| `OrganizationRole` | in Organization | Seven system roles per organization, created with the organization. |
| `OrganizationMember` | in Organization | One user's membership: status, joined, suspended and left timestamps. |
| `OrganizationMemberRole` | in Organization | The many-to-many link between members and roles. Records who assigned the role and when. |
| `OrganizationInvitation` | root | Recipient (e-mail or phone), token hash, roles to grant, status, expiry. |
| `OrganizationDocument` | root | Document metadata and a storage reference. No file content. |
| `OrganizationAddress` | root | Typed address with contact details and optional coordinates. |
| `OrganizationAuditEntry` | append-only | Who did what, to whom, when. Written in the same transaction as the change it records. |

**Organization fields and rules**

| Field | Rule |
|---|---|
| `OrganizationCode` | 3 to 32 characters: letters, digits and single dashes. Starts and ends with a letter or digit. Stored upper-case. **Globally unique, and never changes.** |
| `OrganizationName` | 2 to 200 characters; whitespace is collapsed. |
| `OrganizationType` | `SHIPPER`, `TRANSPORT_COMPANY`, `WAREHOUSE_OPERATOR` or `OTHER`. |
| `TaxCode` | Optional. 5 to 20 characters: letters, digits or dashes, stored upper-case. Indexed but **not unique**: tax codes are not verified yet, so a unique constraint would let anyone block a real company by registering its tax code first. |
| `Email` / `PhoneNumber` | Optional, normalized the same way as in Identity: a lower-case e-mail, or a phone number in E.164 form. |
| `Status` | `ACTIVE`, `SUSPENDED` or `CLOSED`. New organizations are `ACTIVE`. |

**Status transitions.**
- `ACTIVE` to `SUSPENDED`, and back with reactivate.
- `ACTIVE` or `SUSPENDED` to `CLOSED`, which is final.
- Every change, including invitations, documents and addresses, requires an `ACTIVE` organization. Otherwise the request fails with 422 `Organization.NotActive`. Reads are still allowed.
- These transitions exist in the domain but have **no endpoint yet**: suspending or closing an organization is a platform-operator action, deferred to the Administration module.

**Atomic creation.** Creating an organization inserts the organization, its 7 roles, the creator's membership, the creator's OWNER role and an audit entry in **one transaction**. An organization therefore never exists without its owner.

## 2. Membership lifecycle

```
                 suspend                 remove
   (join) ──► ACTIVE ◄──────► SUSPENDED ──────► REMOVED (history, final)
                 │   reactivate                    ▲
                 └─────────────── remove ──────────┘
```

- A member joins in one of two ways: as the creator, who becomes OWNER, or by accepting an invitation.
- A user may belong to many organizations, with different roles in each.
- **At most one current membership** (`ACTIVE` or `SUSPENDED`) per user and organization. The domain and a filtered unique index both enforce this.
- Removal keeps the row, with status `REMOVED` and `LeftAt` set, as history. A removed user can be invited again, which creates a new membership.
- Suspended and removed members have **no access** to the organization. Its endpoints answer them as if it did not exist (404).
- Members cannot suspend, remove or change the roles of **themselves**. They also cannot act on anyone whose highest role ranks at or above their own.
- **Last-owner protection.** The domain refuses to suspend or remove the last active OWNER, or to take the OWNER role from them. Ownership can move only through a transfer.

## 3. Roles and permissions

Roles are **organization-scoped**: each organization has its own rows in `organizations.OrganizationRoles`, and the codes are unique within the organization. They are not Identity roles. Identity's global `PLATFORM_ADMIN` role is unchanged and gives **no** access to organizations.

| Role | Rank | Purpose |
|---|---|---|
| `OWNER` | 100 | Legal owner. Holds every permission and is the only role that can transfer ownership. |
| `ADMIN` | 80 | Runs the organization: profile, members, roles, invitations, documents and addresses. |
| `MANAGER` | 60 | Operational lead: invites staff and manages addresses. |
| `DISPATCHER` | 40 | Operations: sees the members and addresses. |
| `ACCOUNTANT` | 40 | Finance: sees documents and addresses. |
| `DRIVER` | 20 | Driver: sees the organization and its addresses. |
| `MEMBER` | 20 | Default role for invitees. |

### Permission matrix

| Permission | OWNER | ADMIN | MANAGER | DISPATCHER | ACCOUNTANT | DRIVER | MEMBER |
|---|:-:|:-:|:-:|:-:|:-:|:-:|:-:|
| `ORGANIZATIONS.ORGANIZATION.READ` | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| `ORGANIZATIONS.ORGANIZATION.UPDATE` | ✔ | ✔ | | | | | |
| `ORGANIZATIONS.MEMBER.READ` | ✔ | ✔ | ✔ | ✔ | | | |
| `ORGANIZATIONS.MEMBER.MANAGE` (suspend, reactivate, remove) | ✔ | ✔ | | | | | |
| `ORGANIZATIONS.ROLE.ASSIGN` | ✔ | ✔ | | | | | |
| `ORGANIZATIONS.OWNERSHIP.TRANSFER` | ✔ | | | | | | |
| `ORGANIZATIONS.INVITATION.READ` | ✔ | ✔ | ✔ | | | | |
| `ORGANIZATIONS.INVITATION.MANAGE` (invite, revoke) | ✔ | ✔ | ✔ | | | | |
| `ORGANIZATIONS.DOCUMENT.READ` | ✔ | ✔ | ✔ | | ✔ | | |
| `ORGANIZATIONS.DOCUMENT.MANAGE` | ✔ | ✔ | | | | | |
| `ORGANIZATIONS.ADDRESS.READ` | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| `ORGANIZATIONS.ADDRESS.MANAGE` | ✔ | ✔ | ✔ | | | | |

A member with several roles has the union of their permissions. Their rank is that of their highest role. Every active member may read **their own** membership. Read permissions are separate from manage permissions.

### Privilege-escalation rules (on top of the matrix)

1. **Granting a role.** A role can be granted, by assignment or by invitation, only if it ranks **strictly below** the actor's own highest role. An ADMIN can grant MANAGER and the roles below it, but not ADMIN. A MANAGER can invite with DISPATCHER, ACCOUNTANT, DRIVER or MEMBER.
2. **OWNER is never granted.** Not by assignment and not by invitation; only by an ownership transfer.
3. **Managing another member** (status or roles) requires outranking that member's highest role. Nobody can act on themselves.
4. **Revoking an invitation** requires being able to grant every role on it. A MANAGER therefore cannot revoke an invitation an ADMIN sent for MANAGER.
5. **Ownership transfer.** It is done only by an OWNER, and only to another **active** member. In one transaction the new owner gains OWNER and the previous owner's OWNER role is replaced with ADMIN. The number of active owners stays at exactly one.

The matrix and the rules live in `Organizations.Domain.Roles.OrganizationRolePolicy`. They are tested cell by cell in `RolePolicyTests` and end to end in `OrganizationsApiTests.Authorization_matrix_is_enforced_for_lower_roles`.

## 4. Organization-scoped authorization

- Every endpoint requires an authenticated user. The acting user always comes from the access token, through `ICurrentUser`; **user ids in a request are never trusted**.
- Each use case first resolves the caller's **active membership in the organization named in the URL**, then checks the permission:

| Situation | Response |
|---|---|
| No active membership in the organization (including suspended or removed members, and organizations that do not exist) | **404** `Organization.NotFound`. Deliberately indistinguishable, so ids cannot be probed. |
| Member, but the roles lack the permission | **403** `Organization.Forbidden` |
| Change attempted while the organization is not `ACTIVE` | **422** `Organization.NotActive` |
| Rank rule violated | **403** `OrganizationRole.NotGrantable` or `OrganizationMember.NotManageable`; **422** `OrganizationMember.CannotManageSelf` |

- Child resources (members, invitations, documents, addresses) are always looked up by `(organizationId, id)`. An id from another organization is therefore a 404, even for an OWNER.
- Changes to memberships and roles are authorized against the **loaded aggregate** that will be saved. The organization row's version makes the save fail with **409** `Organization.ConcurrentModification` if another request changed members or roles in the meantime, for example if the actor was demoted or a concurrent removal took away the last owner.
- No global role bypasses this. A `PLATFORM_ADMIN` without a membership gets 404 like anyone else. Platform-operator access will come from the Administration module.

**Organization directory (the one exception to membership scoping).** A vehicle owner who chooses an organization as the operator of an operating agreement has to find organizations they are not a member of. `GET /api/organization-directory` supports that, with these limits:
- **Search.** A code prefix or name fragment of at least 2 characters. Results are paged, at most 20 per page.
- **Minimal output.** Only **active** organizations are returned, with id, code, name and type. There are no members, tax code, contacts or dates.
- **Scope.** The caller must be choosing an operator for a vehicle whose agreements they may manage (`VEHICLES.AGREEMENT.MANAGE`, evaluated by Vehicles).
- **Rate limit.** 30 lookups per user per minute.
- **No new eligibility rules.** Membership is not required, and no organization type (for example `TRANSPORT_COMPANY`) is required. Agreement creation still checks the organization: one that is suspended or closed by then is refused with `Party.NotFound`.
- **Performance.** The name match is a contains search with no index, so it may scan the organizations table. Adding a name index was deliberately deferred.

Contract: [api/lookups.md](../api/lookups.md).

**Auditing.** Sensitive operations write an `OrganizationAuditLog` row in the same transaction: organization created or updated; member suspended, reactivated, removed or joined; role assigned or removed; ownership transferred; invitation created, revoked, accepted or rejected; document registered or archived; address added, updated or deleted. Selected operations are also logged through `ILogger`. Tokens and hashes are never written to the audit log or to the application logs.

## 5. Invitation flow

```
inviter (INVITATION.MANAGE)                         recipient (signed in)
  POST /organizations/{id}/invitations  ──token──►   (shared by the inviter: no delivery yet)
     { email | phoneNumber, roles }                  POST /organization-invitations/accept { token }
  ◄── 201 { invitation, token, delivery: NOT_SENT }   ◄── 200 { organizationId, memberId, roles }
```

1. **Create.** The recipient is exactly one normalized e-mail address or E.164 phone number. The person may or may not have an account yet. To avoid account enumeration, the API does **not** check or reveal whether one exists.
   - Roles default to `MEMBER`, and each role must be grantable by the inviter.
   - The server generates a 256-bit token from a CSPRNG (base64url, 43 characters) and stores **only its SHA-256 hash**.
   - The raw token is returned **once**, in the 201 response, which carries `Cache-Control: no-store`. It cannot be retrieved later.
2. **No duplicates.** Each organization and recipient can have only one `PENDING` invitation; a second one is rejected with 409 `Invitation.AlreadyPending`. A pending invitation past its expiry is first marked `EXPIRED`, so a new invitation can then be sent.
3. **Expiry.** The lifetime comes from `Organizations:InvitationLifetime`: 7 days by default, validated at startup to be between 1 hour and 30 days. Listings report an overdue pending invitation as `EXPIRED`, and it is stored as `EXPIRED` the next time anyone tries to use it.
4. **Accept or reject.** Requires the token **and** a signed-in, active account whose e-mail or phone number, as read from Identity, equals the invitation's recipient. Anyone else gets 403 `Invitation.RecipientMismatch`, even when holding the token. The recipient check runs **before** the status check, so a token holder who is not the recipient learns nothing about the invitation, not even whether it has already been used.
   - Acceptance creates the membership with the invited roles and marks the invitation `ACCEPTED`, in **one transaction**.
   - An existing current member gets 409 `OrganizationMember.AlreadyMember`.
5. **Single use.** After the first response, the token is rejected: accepted, rejected, revoked and expired invitations each have their own 422 code. The invitation's row version and the unique membership index together make sure two concurrent acceptances cannot both commit.
6. **Revoke.** Done by INVITATION.MANAGE holders, subject to rule 4 above.

Statuses: `PENDING` → `ACCEPTED` | `REJECTED` | `REVOKED` | `EXPIRED` (all final).

## 6. Documents and addresses

**Documents.**
- `POST /documents` registers metadata only:
  - type: `BUSINESS_REGISTRATION`, `TAX_REGISTRATION`, `TRANSPORT_LICENSE`, `INSURANCE_CERTIFICATE` or `OTHER`;
  - original file name: no path, at most 255 characters;
  - content type: `application/pdf`, `image/jpeg` or `image/png`;
  - size: 1 byte to 20 MB.
- The document starts as `PENDING_UPLOAD`, with a server-generated storage key `organizations/{orgId}/documents/{documentId}`. The client's file name is never used to build the key, and the key is not exposed by the API.
- Lifecycle: `PENDING_UPLOAD` → `UPLOADED` → `VERIFIED` | `REJECTED` (with a reason); `ARCHIVED` from any state except `ARCHIVED`.

**Addresses.**
- Types are `REGISTERED`, `OFFICE`, `WAREHOUSE` and `OTHER`. An organization can have any number of addresses, but at most one `REGISTERED` (legal) address.
- Fields: label, two address lines, ward, district, city, postal code, ISO country code, contact name and phone, and optional latitude and longitude. The two coordinates must be given together, within their valid ranges, and are rounded to 6 decimal places.
- Deleting an address removes its row. Later modules, such as Shipments, should copy address values rather than reference address ids.

## 7. Cross-module integration with Identity

- Organizations stores `UserId` values only. There are no foreign keys into `identity.*` and it never uses `IdentityDbContext`.
- Account facts come from **`Identity.Contracts.IUserDirectory`**, a read-only public interface implemented by Identity.Infrastructure:
  - normalized e-mail and phone, used to verify invitation recipients;
  - whether the account is active;
  - full names, shown in member listings.

  It was added for this module and is the smallest backward-compatible addition. Identity's business logic and migrations were not changed.
- E-mail and phone normalization are duplicated in `Organizations.Domain.Common.ContactIdentifiers`, because modules must not reference another module's Domain. A unit test (`IdentifierParityTests`) checks that they produce the same results as Identity's value objects.

## 8. Known limitations and deferred work

| Area | Status |
|---|---|
| **Invitation delivery** | Not implemented. No e-mail or SMS is sent and the API never claims one was (`delivery: NOT_SENT`). The inviter shares the token. Delivery belongs to the future Notifications module. |
| **Recipient verification** | Identity does not verify e-mail addresses or phone numbers yet, so `EmailVerified` and `PhoneVerified` are always false. Acceptance therefore relies on the secret token plus a matching account identifier. Once verification exists, acceptance should require a verified identifier. |
| **Document files** | No file storage provider is integrated. Upload and download URLs, the `UPLOADED` transition, malware scanning and content validation are not implemented. Documents stay `PENDING_UPLOAD`. |
| **Document verification** | `Verify` and `Reject` exist in the domain only. They are platform-operator actions (Administration module) and have no endpoint. |
| **Organization status changes** | Suspend, reactivate and close have domain support and tests, but no endpoint (platform operators). |
| **Custom roles** | Only the 7 system roles exist. The model, with roles per organization and unique codes and names, allows custom roles later. |
| **Expiry sweeping** | Expired invitations are marked lazily, when used or replaced. There is no background job. |
| **Audit read API** | Audit entries are written but cannot yet be queried through the API. |
| **Invitation roles are fixed at creation** | The roles are checked against the inviter's rank when the invitation is created. If the inviter is later demoted or removed, their pending invitations stay valid. Revoke them explicitly; automatic revocation is deferred. |
| **Read-model authorization checks** | Document, address and invitation-revoke operations check the caller's membership with a read query, not against the versioned Organization row. A member demoted at the same instant can therefore complete one such operation. Membership and role changes are not affected: they are authorized against the versioned aggregate. |
| **Identifier ownership is not proven** | Matching the invitation's e-mail or phone to the account's identifier is **not** proof that the account owns it: Identity does not verify identifiers yet. The secret token is the real factor. Treat invitations as bearer secrets for the intended person until verification exists. |
