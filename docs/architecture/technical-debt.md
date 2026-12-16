# Technical debt

Known defects and design gaps that are accepted for now and need a dedicated change. Each item records the evidence, the
impact, the options and what "done" means. Items are removed when resolved.

## TD-001: SQL Server deadlocks (error 1205) surface as HTTP 500

**Status:** open. Found during the BE-08 review (2026-12-11). Not fixed in BE-08: the fix belongs in BuildingBlocks
and the database configuration, for all modules.

**Current behaviour is a defect.** A request that SQL Server picks as a deadlock victim fails with an unhandled
`SqlException` 1205 and the client receives a generic **500**. That is wrong. The correct outcome is a retry that
succeeds, or a deliberate, documented conflict response.

### Evidence

- **What failed.** In repeated full runs of the SQL Server integration suite, 2 runs out of roughly 14 got a 500 in a
  concurrency test:
  - Drivers: `DriversConcurrencyTests.Racing_assignment_creation_and_termination_never_leaves_an_assignment_for_a_terminated_affiliation`.
  - Vehicles, committed in BE-07: `VehiclesApiTests.Concurrent_verification_of_two_conflicting_agreements_activates_at_most_one`.
- **Deadlock reports.** SQL Server's `system_health` session recorded one deadlock per failure:
  - `drivers.Drivers` ↔ `drivers.DriverAffiliations`;
  - `vehicles.Vehicles` ↔ `vehicles.VehicleOperatingAgreements`.
- **Who deadlocked.** In both cases the victim was a plain read with no open transaction (`trancount` 0) waiting for a
  shared lock, for example loading an aggregate with its children. The winner was the other request's `SaveChanges`
  transaction, waiting for exclusive locks on the same rows. This is a reader/writer deadlock under the database's
  default locking `READ COMMITTED`.
- **Data was not affected.** The victim is rolled back and writes nothing, and the business invariants held: the
  integration tests assert them on every round. The defect is the response, and possibly a lost operation the client
  would have retried after a 409.
- **Identity (checked 2026-12-11, browser refresh-cookie task).** The intermittent Identity race failures are this
  defect.
  - Affected tests: `AuthFlowTests.Logout_racing_a_refresh_always_ends_the_session` (500 instead of 204) and
    `AuthFlowTests.Concurrent_refreshes_with_the_same_token_have_one_winner_whose_tokens_stay_valid` (500 instead of
    409). A third test was seen failing the same way on 2026-12-11 (cookie-decision verification), again with a
    matching deadlock: `AuthFlowTests.Repeated_concurrent_refresh_races_never_produce_two_successes_or_a_revoked_session`.
  - The same verification measured 5 failing runs in 20 loops of the Identity integration tests, plus 1 in 7 full
    integration runs. All 6 failures matched a deadlock.
  - Each failure matched one `system_health` deadlock between `identity.RefreshTokens` and `identity.UserSessions`.
  - The failure reproduces on unchanged `master` (1 run in 15).
  - It became more frequent once the browser-session SQL Server tests (which include an 8-way concurrent refresh) ran
    in parallel with them: 3 runs in 10.
  - The browser concurrent-refresh test has the same exposure. It deliberately asserts exactly one 200 and 409 for
    every loser, with no 500 tolerance, so a deadlock fails it visibly instead of being hidden.
  - The rotation invariants held in every failed run.
- **Organizations (confirmed 2026-12-16, BE-08 M3 pre-commit review).** A separate case from Identity, with its own
  tables and code path. It is a production concurrency defect, not a flaky test.
  - Affected test: `OrganizationsSecurityTests.Concurrent_removal_and_role_change_of_one_member_never_both_commit` (a
    member removal racing a role assignment on the same member).
  - Production path: `OrganizationRepository.GetAggregateAsync` loads the organization with `AsSplitQuery()`. Its
    member-roles split query is a plain `READ COMMITTED` read with no explicit transaction.
  - Lock cycle, one `system_health` deadlock between `organizations.Organizations` and
    `organizations.OrganizationMembers` per failure:
    - **Reader:** the member-roles split query holds a shared lock on the `Organizations` row and waits for a shared
      lock on an `OrganizationMembers` row.
    - **Writer:** the member-removal `SaveChanges` transaction holds an exclusive lock on the `OrganizationMembers` row
      and waits for an exclusive lock on the `Organizations` row (the row-version bump).
    - SQL Server picks the reader as the victim. The 1205 is unhandled, so the request ends in a generic **500**.
  - Deadlock reports at 03:14:53, 03:41:24 and 03:41:56 UTC (2026-12-16), each matching an observed failure.
  - Two captured failures show the 500 (a response with no `errorCode`, refused by the test's assertion) and the
    `SqlException` 1205 raised while reading results for `OrganizationsDbContext`.
  - Reproduction: 0 failures in 40 isolated runs of the test; 2 failures in 8 full integration runs. It appeared only
    under full-suite load; these counts are too small to state a rate.
  - The test is correct. Every valid interleaving gives two 200s, or one 200 plus a 409
    `Organization.ConcurrentModification` or a 404 `OrganizationMember.NotFound`, and the test accepts exactly those.
    The 500 is caused by the deadlock.

### Where it currently shows

- **Unmapped everywhere.** No module maps 1205, and no module context uses a retrying execution strategy
  (`AddSqlServerModuleDbContext` is called without `configureSqlServer` everywhere).
- **Unit-of-work mappings miss it.** They map only optimistic-concurrency and unique-key failures, and they only see
  `SaveChanges`. The observed victims were queries, which no unit of work sees.
- **The Drivers test does not fix it.** The free-running Drivers race test tolerates a 500 *only* when the API logged
  a matching 1205 in that round, and it still asserts the invariant. That is a test-side accommodation of this open
  defect.

### Work to do

1. **Evaluate `READ_COMMITTED_SNAPSHOT`** on `FreightPlatformDb`.
   - Readers would no longer take shared locks, which removes this whole class of reader/writer deadlock.
   - Check the tempdb version-store load.
   - Check the semantics of every module's concurrency design. The Drivers lock rows and all row-version checks rely
     on `UPDATE … WHERE RowVersion = @original`, which still sees the latest committed row under RCSI. Confirm that,
     and any read-then-decide sequences, module by module.
   - Decide how it is applied. `ALTER DATABASE … SET READ_COMMITTED_SNAPSHOT ON` cannot run inside a migration
     transaction, so it needs a deployment step or a non-transactional migration, plus an exclusive moment on the
     database.
   - RCSI does not remove writer/writer deadlocks, so items 2 and 3 are still needed.
2. **Bounded retry of transient deadlocks.**
   - Add one BuildingBlocks convention for all module contexts: a retrying execution strategy limited to error 1205,
     with a small attempt count (for example 3) and jittered back-off. Do not retry every transient error by default.
   - **Retry safety.** A deadlock victim's transaction is always rolled back, so re-running the query or the whole
     `SaveChanges` is safe.
     - It must cover the use case's single `SaveChanges`. A user-initiated transaction would need
       `strategy.ExecuteAsync` around the whole unit.
     - Re-run reads and writes keep the row-version and lock-row checks, so a retry that lost the race still ends in
       409, never in a double write.
   - **Idempotency.** Never retry when the commit outcome is unknown (connection loss during commit): a client-generated
     key or a duplicate insert could then apply twice. That is why the retry list must stay 1205-only unless
     idempotency is proven per use case.
3. **API error mapping.**
   - If retries are exhausted, map 1205 in one place: the global exception handling or `ResultHttpMapper` path.
   - The response should be a ProblemDetails **409** (or 503 with `Retry-After`; decide which and document it in
     `docs/api/error-handling.md`), with a stable error code such as `Database.ConcurrencyDeadlock` and a message
     telling the client to retry.
   - Log it as a warning with the operation, not as an unhandled error.
4. **Regression tests (real SQL Server).**
   - Drivers: the assignment create-vs-terminate race. Vehicles: the concurrent agreement verification. Identity: the
     logout-vs-refresh race and the concurrent refresh tests (native and browser mode).
   - Run them many rounds under parallel load and assert no 500 at all. Then remove the 1205 tolerance from
     `DriversConcurrencyTests` and make the Vehicles test assert 409/422 only, as it does today.
   - A deterministic reproduction, for example holding a transaction open with a test interceptor, is preferable to
     load-based detection.

### Done when

The approved approach (RCSI and/or retry plus mapping) is implemented for every module context, no concurrency test
accepts a 500, the error contract is documented, and the deadlock regression tests pass repeatedly.
