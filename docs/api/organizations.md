# Organizations API

All endpoints require a bearer access token (`401` without one). Organization access is checked against the caller's own membership in that organization; see the [authorization rules and permission matrix](../business/organizations.md#3-roles-and-permissions). Errors are RFC 7807 ProblemDetails with an `errorCode` ([error handling](error-handling.md)).

Enum values are UPPER_SNAKE codes, accepted case-insensitively (`TRANSPORT_COMPANY`, `SUSPENDED`, ...).

**Collections** return `{ items, page, pageSize, totalCount, totalPages }`:
- query parameters `page` (default 1) and `pageSize` (default 20, at most 100);
- invalid values return `400 Paging.Invalid`.

## Endpoints

| Method and route | Permission | Success |
|---|---|---|
| `POST /api/organizations` | authenticated; caller becomes OWNER | 201 `OrganizationDto` |
| `GET /api/organizations?type=` | own active memberships | 200 page of `OrganizationDto` |
| `GET /api/organizations/{orgId}` | ORGANIZATION.READ | 200 `OrganizationDto` (with the caller's `membership`: memberId, roles, permissions) |
| `PUT /api/organizations/{orgId}` | ORGANIZATION.UPDATE | 200 `OrganizationDto` (code cannot change) |
| `GET /api/organizations/{orgId}/roles` | ORGANIZATION.READ | 200 roles with rank and permissions |
| `GET /api/organizations/{orgId}/members?status=&role=` | MEMBER.READ | 200 page of `OrganizationMemberDto` (default: current members; `status=REMOVED` for history) |
| `GET /api/organizations/{orgId}/members/{memberId}` | MEMBER.READ, or own membership | 200 `OrganizationMemberDto` |
| `POST /api/organizations/{orgId}/members/{memberId}/suspend` | MEMBER.MANAGE + outrank | 200 `OrganizationMemberDto` |
| `POST /api/organizations/{orgId}/members/{memberId}/reactivate` | MEMBER.MANAGE + outrank | 200 `OrganizationMemberDto` |
| `DELETE /api/organizations/{orgId}/members/{memberId}` | MEMBER.MANAGE + outrank | 200 `OrganizationMemberDto` (status `REMOVED`) |
| `PUT /api/organizations/{orgId}/members/{memberId}/roles/{roleCode}` | ROLE.ASSIGN + outrank + grantable | 200 `OrganizationMemberDto` (idempotent) |
| `DELETE /api/organizations/{orgId}/members/{memberId}/roles/{roleCode}` | ROLE.ASSIGN + outrank + grantable | 200 `OrganizationMemberDto` |
| `POST /api/organizations/{orgId}/ownership-transfer` `{ newOwnerMemberId }` | OWNERSHIP.TRANSFER | 200 new owner's `OrganizationMemberDto` |
| `POST /api/organizations/{orgId}/invitations` `{ email \| phoneNumber, roles[] }` | INVITATION.MANAGE + grantable | 201 `{ invitation, token, delivery: "NOT_SENT" }`, `Cache-Control: no-store` |
| `GET /api/organizations/{orgId}/invitations?status=` | INVITATION.READ | 200 page of `OrganizationInvitationDto` (no token, no hash) |
| `POST /api/organizations/{orgId}/invitations/{invitationId}/revoke` | INVITATION.MANAGE + can grant its roles | 200 `OrganizationInvitationDto` |
| `POST /api/organization-invitations/accept` `{ token }` | signed-in recipient | 200 `{ organizationId, organizationName, memberId, roles }` (rate limited) |
| `POST /api/organization-invitations/reject` `{ token }` | signed-in recipient | 204 (rate limited) |
| `POST /api/organizations/{orgId}/documents` `{ documentType, originalFileName, contentType, fileSize }` | DOCUMENT.MANAGE | 201 `OrganizationDocumentDto` (`PENDING_UPLOAD`) |
| `GET /api/organizations/{orgId}/documents?type=&status=` | DOCUMENT.READ | 200 page of `OrganizationDocumentDto` |
| `GET /api/organizations/{orgId}/documents/{documentId}` | DOCUMENT.READ | 200 `OrganizationDocumentDto` |
| `POST /api/organizations/{orgId}/documents/{documentId}/archive` | DOCUMENT.MANAGE | 200 `OrganizationDocumentDto` |
| `POST /api/organizations/{orgId}/addresses` | ADDRESS.MANAGE | 201 `OrganizationAddressDto` |
| `GET /api/organizations/{orgId}/addresses?type=` | ADDRESS.READ | 200 page of `OrganizationAddressDto` |
| `GET /api/organizations/{orgId}/addresses/{addressId}` | ADDRESS.READ | 200 `OrganizationAddressDto` |
| `PUT /api/organizations/{orgId}/addresses/{addressId}` | ADDRESS.MANAGE | 200 `OrganizationAddressDto` |
| `DELETE /api/organizations/{orgId}/addresses/{addressId}` | ADDRESS.MANAGE | 204 |

**Organization directory.** `GET /api/organization-directory?vehicleId=&search=&type=&page=&pageSize=` is the one organization endpoint that is not scoped to the caller's memberships. It lists **active** organizations by code prefix or name fragment, returning only id, code, name and type, at most 20 per page. It serves choosing the operator of a vehicle operating agreement, and so requires a `vehicleId` whose agreements the caller may manage (`VEHICLES.AGREEMENT.MANAGE`, evaluated by Vehicles). It is limited to 30 lookups per user per minute. Contract, errors (`OrganizationDirectory.SearchInvalid`, `Organization.TypeInvalid`, `Paging.Invalid` with a maximum page size of 20) and privacy rules: [lookups.md](lookups.md).

Permission names are abbreviated: the full form is `ORGANIZATIONS.<name>`. **Outrank** means the caller's highest role ranks above the target member's. A member can never be their own target. **Grantable** means the role ranks strictly below the caller's own, and is never OWNER.

## Error codes

| Status | errorCode |
|---|---|
| 400 | `OrganizationDirectory.SearchInvalid`, `Organization.CodeInvalid`, `Organization.TypeInvalid`, `Organization.NameInvalid`, `Organization.TaxCodeInvalid`, `Organization.EmailInvalid`, `Organization.PhoneNumberInvalid`, `OrganizationRole.Unknown`, `OrganizationMember.StatusInvalid`, `Invitation.RecipientRequired`, `Invitation.RecipientEmailInvalid`, `Invitation.RecipientPhoneInvalid`, `Invitation.TokenRequired`, `Invitation.StatusInvalid`, `Document.TypeInvalid`, `Document.StatusInvalid`, `Document.FileNameInvalid`, `Document.ContentTypeNotAllowed`, `Document.FileSizeInvalid`, `Address.TypeInvalid`, `Address.*Invalid`, `Address.CoordinatesIncomplete`, `Address.CoordinatesOutOfRange`, `Paging.Invalid` |
| 403 | `Organization.Forbidden`, `OrganizationRole.NotGrantable`, `OrganizationMember.NotManageable`, `Invitation.RecipientMismatch`, `Invitation.AccountInactive` |
| 404 | `Organization.NotFound` (also: not a member), `OrganizationMember.NotFound`, `Invitation.NotFound`, `Document.NotFound`, `Address.NotFound` |
| 409 | `Organization.CodeAlreadyExists`, `Organization.ConcurrentModification`, `OrganizationMember.AlreadyMember`, `Invitation.AlreadyPending`, `Address.RegisteredAddressExists` |
| 422 | `Organization.NotActive`, `Organization.LastOwner`, `Organization.TransferTargetNotActive`, `OrganizationMember.CannotManageSelf`, `OrganizationMember.NotActive`, `OrganizationMember.NotSuspended`, `OrganizationMember.RoleRequired` (last role), `OrganizationRole.OwnerRequiresTransfer`, `Organization.NotOwner`, `Organization.TransferToSelf`, `Invitation.Expired`, `Invitation.AlreadyAccepted`, `Invitation.AlreadyRejected`, `Invitation.Revoked`, other domain rule violations |
