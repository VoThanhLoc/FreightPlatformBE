# Party lookups API

Two read-only endpoints let a client **choose a party by something a person knows**, instead of typing an id:

- `GET /api/identity/user-lookup`: one active user, by exact e-mail address or phone number.
- `GET /api/organization-directory`: active organizations, by code prefix or name fragment.

Today they serve two flows:
- choosing the **operator** of a vehicle operating agreement (user or organization);
- choosing the **driver** of an affiliation (user).

Errors are RFC 7807 ProblemDetails with an `errorCode` ([error handling](error-handling.md)).

> **A lookup result is only a suggestion.** The use case that later receives the id checks it again. Agreement creation
> still refuses a user or organization that is missing or not active (400 `Party.NotFound`), and affiliation creation
> still applies its own rules (422 `Affiliation.RequiresDriverMember`). A party can become suspended or closed between
> the lookup and the submission.

## Authorization: scoped to the resource being worked on

Neither endpoint uses a global permission, and `PLATFORM_ADMIN` grants nothing here. The business permissions involved
belong to a party: a user acting for themself, or an organization the user is an active member of. The module that owns
each permission evaluates it, through its public contract. The host (`LookupContextAuthorizer`) only passes the context
along and returns that module's verdict unchanged.

Every request names **exactly one context**:

| Context | Allowed when | Evaluated by | Denials |
|---|---|---|---|
| `vehicleId` | the caller may create operating agreements for the vehicle: they act for its managing party, that party grants `VEHICLES.AGREEMENT.MANAGE` (OWNER, ADMIN, or an individual owner), and the party is active | `Vehicles.Contracts.IVehicleAgreementAuthorization`, the same check as `POST …/operating-agreements` | 404 `Vehicle.NotFound` (unknown, or no relation: ids cannot be probed), 403 `Vehicle.Forbidden` (for example MANAGER, DISPATCHER, or an operator of the vehicle), 422 `Vehicle.PartyNotActive` |
| `organizationId` | the caller may manage the organization's driver affiliations: an active member holding `DRIVERS.AFFILIATION.MANAGE` (OWNER, ADMIN) in an active organization | `Drivers.Contracts.IDriverAffiliationAuthorization`, the same check as `POST …/driver-affiliations` | 404 `Organization.NotFound` (unknown, or not a member), 403 `Organization.Forbidden`, 422 `Organization.NotActive` |

An anonymous caller gets **401**.

## `GET /api/identity/user-lookup`

| Query | Rules |
|---|---|
| `email` | Exact address, at most 254 characters. Trimmed and compared lower-case, like registration and sign-in. |
| `phoneNumber` | Exact number in **E.164** form, at most 32 characters: `+84901234567`. Spaces, dashes, dots and parentheses are ignored, and a leading `00` counts as `+`. National formats such as `0901234567` are rejected. **URL-encode the `+` as `%2B`**: an unencoded `+` arrives as a space, and the number is then rejected. |
| `vehicleId` / `organizationId` | The context (see above). |

Exactly one of `email` and `phoneNumber` is required. There is no name search, no listing and no paging.

```http
GET /api/identity/user-lookup?vehicleId=0193f…&email=nguyen.van.a%40example.com
GET /api/identity/user-lookup?organizationId=0193e…&phoneNumber=%2B84901234567
```

**200**, with only these two fields:

```json
{ "id": "0193a8c0-…", "fullName": "Nguyen Van A" }
```

The response never contains the e-mail address, phone number, status, roles, permissions, last sign-in or any other
account data.

**Order of checks and errors:**

1. **400** model validation (`ValidationProblemDetails` with `errors`): no identifier or both, no context or both, an
   identifier over its maximum length, or an id that is not a GUID.
2. **401 / 403 / 404 / 422**: authorization of the context (table above).
3. **400** `User.LookupIdentifierInvalid`: the e-mail address or phone number is not valid. This is checked only after
   authorization, so a caller without access learns nothing about the identifier.
4. **404** `User.NotFound`: no **active** account has this identifier. An unknown account and a **suspended** account
   get exactly the same response.
5. **429**: the lookup rate limit was exceeded.

## `GET /api/organization-directory`

| Query | Rules |
|---|---|
| `vehicleId` | **Required.** The vehicle the caller is choosing an operator for (context `vehicleId` above). |
| `search` | Required. 2 to 100 characters after trimming. |
| `type` | Optional: `SHIPPER`, `TRANSPORT_COMPANY`, `WAREHOUSE_OPERATOR` or `OTHER`, case-insensitive. |
| `page`, `pageSize` | Page 1 and 20 items by default; **at most 20** per page. |

**Matching rules:**
- an organization matches when its **code starts with** the search text, **or** its **name contains** it, ignoring case;
- only **`ACTIVE`** organizations are returned; suspended and closed ones never are;
- the caller does **not** need to be a member of the organizations found;
- there is no restriction by organization type (for example to `TRANSPORT_COMPANY`) unless the caller filters by `type`;
- results are sorted by name, then id.

```http
GET /api/organization-directory?vehicleId=0193f…&search=abc&type=TRANSPORT_COMPANY&page=1&pageSize=20
```

**200:**

```json
{
  "items": [
    { "id": "0193b…", "organizationCode": "ABC001", "organizationName": "ABC Transport", "organizationType": "TRANSPORT_COMPANY" }
  ],
  "page": 1, "pageSize": 20, "totalCount": 1, "totalPages": 1
}
```

Items never contain the tax code, e-mail address, phone number, members, status or dates.

**Order of checks and errors:**

1. **400** model validation: `vehicleId` is missing or not a GUID, or `type` is over 40 characters.
2. **401 / 403 / 404 / 422**: authorization of the vehicle context.
3. **400** `OrganizationDirectory.SearchInvalid`: `search` is missing, or shorter than 2 or longer than 100 characters
   after trimming.
4. **400** `Organization.TypeInvalid`.
5. **400** `Paging.Invalid`: `page` < 1, or `pageSize` outside 1–20.
6. **429**: the lookup rate limit was exceeded.

**Performance note.** The code prefix match uses the unique code index. The name match (`LIKE '%…%'` on the upper-cased
name) cannot use an index and **may scan the organizations table**. No name index exists for now, by decision. Revisit
this if the table grows large.

## Rate limit

Both endpoints use the `lookup` policy: a fixed window of **30 requests per minute per authenticated user**,
configured as `RateLimiting:Lookup:PermitLimit` and `WindowSeconds`.
- **One shared budget.** The two endpoints share each user's budget, and every response counts toward it, including 404s.
- **Per user, not per IP.** The partition is the user id from the validated access token and live session, so users
  behind one IP address do not share a budget.
- **Anonymous requests** are limited per IP in a separate partition. They are refused with 401 anyway, and they can
  never draw on a user's budget. A request with an invalid token counts as anonymous.
- **When exceeded:** 429 ProblemDetails with a `Retry-After` header.

## Privacy guarantees

- **Users are found only by an exact identifier** that the caller already knows. No search returns lists of people.
- **Suspended accounts look unknown.** A suspended account gets the same 404 as one that does not exist, so a lookup
  never reveals that it exists.
- **Minimal output.** User lookups return only `id` and `fullName`. Organization results return only `id`, code, name
  and type.
- **Scoped, rate-limited access.** Only callers managing a concrete vehicle or organization can call the endpoints, and
  each user has a limited budget, which bounds identifier probing.
- **Nothing sensitive is logged.** Identifiers and search text are never logged. The request line, which contains the
  query string, is not logged: `Microsoft.AspNetCore` logs at Warning. EF Core logs SQL parameters without their values.
