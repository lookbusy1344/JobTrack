# Changelog

All notable changes to JobTrack are recorded here. Format follows
[Keep a Changelog](https://keepachangelog.com/); this project uses
`MAJOR.MINOR.PATCH` release numbers.

## [1.3.3] — 2026-12-09

Platform release: moves to .NET 11 and EF Core 11, supports PostgreSQL 18
and 19, and brings Awaiting Progress back under its 200 ms ceiling on
PostgreSQL 18.

### Changed

- Targets .NET 11 (SDK 11.0.100). The container images build on
  `aspnet:11.0-resolute` and `11.0-resolute-chiseled` (Ubuntu 26.04).
- EF Core and Npgsql move to 11.0. `ExecuteSqlInterpolatedAsync` call sites
  move to `ExecuteSqlAsync`; the raw-SQL architecture guards cover
  `ExecuteSql`, `ExecuteSqlAsync` and `ExecuteSqlInterpolated`.
- PostgreSQL 18 and 19 are both supported. Cloud SQL stays on 18; the local
  development instance runs 19.
- Schema version 0031 turns PostgreSQL JIT off for the database
  ([ADR 0072](docs/decisions/0072-postgresql-jit-off.md)). On PostgreSQL 18,
  where JIT defaults to on, Awaiting Progress spent 120–190 ms per call
  compiling. The Cloud SQL deploy script sets the instance flag `jit=off`.
- The Awaiting Progress candidate query joins the blocked set once instead of
  probing it twice per row. Schema version 0032 keeps `job_prerequisite`
  statistics current, so the blocked-set estimate starts from real row
  counts ([ADR 0073](docs/decisions/0073-awaiting-progress-blocked-set-costing.md)).
  Estimated cost on the realistic tree falls from 3.7e8 to 1.9e4; a new
  performance test guards it.
- Native SQLite is pinned to 3.55.0 over the bundle's 3.53.4.
- Analyzer rules are tightened in `.editorconfig`: exhaustive enum switches
  (IDE0010/IDE0072), .NET 11 rules, and modern C# idioms.
- `scripts/commit-gate.sh` and `scripts/pre-push.sh` gate agent commits and
  pushes; fast-test timeouts can be overridden for hosted CI runners.
- Dependencies updated: ASP.NET Core and EF Core 11.0.1, Npgsql 11.0.0,
  Microsoft.OpenApi 3.11.1, NodaTime 3.3.7, QRCoder 1.9.0, and analyzer and
  test packages. `THIRD-PARTY-NOTICES.md` matches `Directory.Packages.props`
  again.

### Fixed

- The PostgreSQL deploy and backup/restore tests check the
  `jobtrack_domain` role's grants instead of the removed
  `jobtrack_application` role.
- Browser tests answer the passkey-removal confirmation, and a new test
  proves that dismissing it keeps the passkey.

## [1.3.2] — 2026-10-15

Maintenance release: passkey and two-factor UI fixes on `/Account/Security`,
a viewer-zone fix on the rota page, stricter build-time guards, and
dependency updates.

### Fixed

- Safari no longer moves focus to the two-factor setup code field when
  `/Account/Security` loads, which pulled focus away from passkey creation.
  The field opts out of one-time-code autofill.
- Removing a passkey asks for confirmation before it posts.
- The passkey table gives renaming its own column, so the rename field, its
  button and the remove button no longer wrap onto separate lines.
- The rota page's "add schedule version" form defaults its start date to today
  in the viewer's own time zone instead of the server's local date.
- The Browse tree's blocked-row flag icon keeps a fixed size instead of
  shrinking with the row's content.

### Changed

- Direct system-clock reads (`DateTime.Now`/`UtcNow`/`Today`,
  `DateTimeOffset.Now`/`UtcNow`) are banned outside tests through
  `Microsoft.CodeAnalysis.BannedApiAnalyzers`; time comes from Noda Time's
  `IClock`.
- Non-exhaustive switch expressions and unawaited tasks (CS4014) are pinned
  to build errors, independent of `TreatWarningsAsErrors`.
- The constant-table architecture guard is renamed
  `CodeStyle_NoStaticReadonlyMutableTable`, matching the other `CodeStyle_`
  guards.
- Dependencies updated: ASP.NET Core and EF Core 10.0.13, Microsoft.OpenApi
  2.12.2, NodaTime 3.3.5, QRCoder 1.8.1, and analyzer and test packages.
  `THIRD-PARTY-NOTICES.md` matches `Directory.Packages.props` again.

## [1.3.1] — 2026-09-19

Fresh-eyes security review of the auth/authorization surface with v1.3.0's
passkey feature in focus, plus a follow-on remediation of the persistence
failure-classification gaps it surfaced. No high- or medium-severity issue
remained open at release.

### Security

- Anonymous passkey option and assertion requests now use distinct rate-limit
  key namespaces, both scoped to the remote address, closing a cross-origin
  limit-sharing gap.
- The in-process rate limiter's partition admission is atomic and evicts
  bounded, so a denied request can no longer churn unrelated partitions and an
  unseen caller is still admitted under capacity pressure.
- Password login now performs exactly one verification per attempt — a
  configured dummy hash is checked for unknown, disabled, or already-locked
  accounts — closing a timing side-channel that distinguished those cases from
  a live account with a wrong password. A lockout-tripping attempt is exempt,
  since it has already verified a real password.
- Password-change failures apply the shared account lockout ceiling and persist
  lockout state and audit atomically with the failure, across both providers.
- `/Account/ConfirmAccess`'s `returnUrl` is validated with the same
  `IsLocalUrl` guard the redirects already apply before being reflected into
  the form action and passkey URLs, closing a reflected-XSS and open-redirect
  exposure.

### Fixed

- A concurrency conflict when two eligible actors start the same fresh
  Waiting leaf at once no longer leaks a raw `DbUpdateConcurrencyException`
  out of the library; the loser gets a `ConcurrencyConflictException` and the
  Work page retries via PRG instead of a 500.
- `CorrectSessionAsync` rejects a correction that sets `StartedAt` in the
  future, matching the check `StartSessionAsync` already applies — previously
  it could lock a leaf out of every ending command.
- Provider write failures are classified as integrity, transient, or unknown
  instead of every catch-all treating a database failure as an invariant
  violation or a taken username. A deadlock, serialization failure, or busy
  database now surfaces as a 503 with `Retry-After: 1` (API) or a "database is
  busy, try again" page, instead of a false 409; a dropped connection, timeout,
  or resource exhaustion propagates unwrapped instead of being misreported.
  SQLite failures are classified by concrete result code rather than
  `DbException.IsTransient`, which SQLite does not implement.

### Changed

- Every `lock` statement uses .NET 10's `System.Threading.Lock` type, with an
  architecture guard covering C# and Razor to keep future lock targets on it.
- Every `InvariantViolationException` constraint id is a named constant
  (`ConstraintIds`) instead of an independently typed string literal at each
  throw and comparison site, fixing one drifted duplicate id along the way.
- The readiness index is built once per page instead of once per row,
  improving subtree and Awaiting Progress query performance.
- Updated NuGet dependencies (`Microsoft.NET.Test.Sdk`).

## [1.3.0] — 2026-09-15

### Added

- **Passkey sign-in** (ADR 0071). An employee can sign in with a passkey — Face
  ID, Touch ID, Windows Hello, or a security key — as an optional primary
  credential. Built on ASP.NET Core Identity 10's native WebAuthn support, no
  third-party library. The authentication model has three paths: username and
  password; username, password, and TOTP; or a passkey alone. A user-verified
  passkey needs no separate TOTP step.
- **Passkey management on `/Account/Security`** — a hub listing an employee's
  passkeys and TOTP state, with enrolment, rename, and remove ceremonies. The
  raw credential ID is never exposed.
- **Username-less passkey sign-in** on the login page, with progressive
  enhancement so the password form still works where WebAuthn is unavailable.
- **Passkey step-up** on `/Account/ConfirmAccess` for re-authentication.
- **Administrator passkey reset** on `/Admin/ManageEmployeeAccount` and an
  AdminCli `reset-passkeys` emergency command. Password fallback plus
  administrator reset is the whole recovery model — no passkey-only accounts, no
  public registration, no automated recovery.
- **Passkey-sign-in audit kinds**, and logging of enrolment failure reasons.

Every account keeps a password. Disabling the feature flag hides enrolment and
sign-in but retains stored credentials and leaves password and TOTP working.

### Changed

- Shortened the top-bar nav labels to **Security** and **API**.
- Gave `btn-outline-secondary` an accessible Console skin.
- Updated NuGet dependencies.

## [1.2.0] — 2026-08-24

### Changed

- **The Active column's "Unstarted" leaf status is merged into "Waiting"**
  (ADR 0070). An open leaf yet to be worked now reads *Waiting* whether or not
  a `leaf_work` record exists yet: starting one auto-attaches the record, so the
  two states were indistinguishable to the user and the split only leaked an
  internal detail. The unacknowledged-request status keeps its own distinct
  pill, and the terminal, paused, closed and active states are unchanged.
- Updated NuGet dependencies (Roslynator.Analyzers, AwesomeAssertions, FsCheck).

### Documentation

- Added an end-user **leaf status reference** — full name, short form, and
  meaning for every Active-column status — to `docs/behaviour-overview.md`,
  summarised as a quick table in the README.
- Documented the **computed branch rollup** (Success once every leaf beneath a
  branch has succeeded, Unfinished otherwise; derived at read time, never
  stored) in the same two places.

## [1.1.2] — 2026-08-19

### Changed

- Tightened the method-length architecture guard from 100 to 75 executable
  lines and added a hard file-length guard (1000 lines production/sample C#,
  500 Razor, 2000 test C#, no exception mechanism). Decomposed the eleven
  methods and nine files that exceeded the new ceilings — including
  `Program.Main` and `MapJobTrackApi` — without behaviour change. The file
  guard measures a C# file in code lines — lines carrying at least one token —
  so comments and blank lines no longer consume the budget; Razor stays on
  physical lines.
- Updated NuGet dependencies (Roslynator.Analyzers, xunit.runner.visualstudio).

### Fixed

- PostgreSQL command ports now truncate written timestamps to microsecond
  precision, so a re-read of an unchanged column can't disagree with the
  in-memory value returned from the write that produced it.
- Corrected culture handling and a missing connection string in the
  `jobtrack_live` launch profile that caused startup failures.
- Widened a browser-fixture readiness timeout and fixed fast-test failures
  surfaced by CI running in a dedicated repository.

## [1.1.1] — 2026-08-16

### Changed

- **Node rate overrides are forbidden on the root node** (ADR 0069). A root override
  applied to a worker's entire tree, silently outranking their own hourly rate — a
  restatement of `user_cost_rate`/`default_hourly_rate`, not a genuine per-node
  deviation. Attempting one now fails at the boundary.
- Hardened architecture guards: closed generic struct sizes are now measured, and
  the code style guards (including the nested-ternary and empty-property-pattern
  rules) are stricter.
- Updated NuGet dependencies.

## [1.1] — 2026-08-13

### Added

- **Browse status legibility.** Completed branches now show a *closed* status and
  are visually marked; inactive leaf states are distinguished rather than merged;
  the *Active* status is retained on narrow/phone displays instead of being dropped
  in the responsive reflow.
- **Complete jobs from Awaiting Progress**, shortening the common one-click
  completion workflow.
- **Concurrency-conflict logging** on every Razor Page recovery path and in the
  external HTTP API.
- **Failure logging** for refused deletes, API invariant violations, and
  missing-rate failures — previously silent paths now leave a trail.

### Changed

- Consolidated presentation primitives, request conventions, the integration test
  harness, scenario arrangements, actor/request persistence mechanics, and the
  application tracing lifecycle (code-reduction pass across ~483 files).
- New house-style rule forbidding nested ternary expressions, enforced by the
  renamed `CodeStyle_*` architecture guards; existing nested ternaries removed.
- Pinned SDK bumped to 10.0.400; `Dockerfile.postgresql` pinned to an image digest.
- Humanized README rewrite, refreshed code-volume figures, and updated v1.1
  external HTTP API reference.
- Monitoring notifies on incident open only.

### Fixed

- Deleting a job node now also removes its request-intake rows (ADR 0068).
- `work_session` deletion routed through a narrow function; cascade-delete moved
  out of an already-deployed schema version into a new forward-only script.
- Tightened privilege isolation for credential administration, retained-history
  deletion, and `job_request` DELETE grants; rate-limit function inputs constrained.
- Bounded readiness dependency probes; removed the split write-up autosave.
- Preserved outcomes in active pills, consolidated child row statuses, limited
  overdue child deadlines to open nodes, truncated long recently-visited node
  titles, and widened job descriptions on responsive layouts.

## [1.0] — 2026-08-11

Initial release.
