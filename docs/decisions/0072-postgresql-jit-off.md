# ADR 0072: PostgreSQL JIT is off on every JobTrack database

**Status:** Accepted
**Date:** 2026-12-08
**Relates to:** ADR 0011 (forward-only schema versions), ADR 0066 (Cloud Run and Cloud SQL topology).

## Context

JobTrack supports PostgreSQL 18 and 19. Cloud SQL offers 18 as its newest major; local development
runs 19. PostgreSQL 18 defaults `jit` to `on`; 19 defaults it to `off`.

The Awaiting Progress candidate query composes the inlined `job_node_blocked()` recursive CTE. The
planner overestimates that CTE by several orders of magnitude, so the query's estimated cost reaches
about 4×10⁸, far above `jit_above_cost` (10⁵) and the inlining and optimisation thresholds. On
PostgreSQL 18 every execution then spends 120–190 ms compiling the plan with LLVM. The query itself runs in
under 80 ms. With identical server settings, the plans on 18 and 19 are the same; only the JIT step
differs.

Measured with `JobTrack.Database.PerformanceTests`, both majors in the same container setup:

| Scenario | PG 18, JIT on | PG 18, JIT off | PG 19 |
|---|---|---|---|
| Awaiting Progress, default page | 194–218 ms | 75 ms | 102 ms |
| Awaiting Progress, root-scoped page (ceiling 200 ms) | 293–304 ms | 138 ms | 127 ms |
| Awaiting Progress, every leaf Waiting (~193,500 rows) | — | 980 ms | 919 ms |

No JobTrack query is a long, CPU-bound analytic scan of the kind JIT pays back on.

## Decision

1. Schema version `0031_database-jit-off.sql` runs `ALTER DATABASE <current> SET jit = off`, then
   `SET jit = off` for the deploying session. Every session on a deployed database runs with JIT off,
   whatever the server default. The setting belongs to the database, so it reaches every host (Web,
   AdminCli, provisioning jobs) and every test database without per-connection configuration.
2. `scripts/deploy-cloudrun-postgresql.sh` also sets the Cloud SQL flag `jit=off` on the instance.
   The flag also covers sessions on other databases of the instance and operator sessions.
3. Both majors stay supported. The test suites run against 19 by default and against 18 through
   `JOBTRACK_TEST_POSTGRES_ADMIN_CONNECTION_STRING` (developer guide).

## Consequences

- A session opened before the deploy keeps its old `jit` value until the pool recycles it.
- A future query that would gain from JIT does not get it. Enable it per statement or per
  transaction (`SET LOCAL jit = on`) where a measurement shows the gain.
- ADR 0073 removes the inflated candidate-query cost: the query joins the blocked set once, and
  `job_prerequisite` keeps current statistics.
- `ALTER DATABASE` requires the deploying role to own the database or belong to its owning role.
  On Cloud SQL the `postgres` admin user is a member of `cloudsqlsuperuser`, which owns databases
  created through `gcloud sql databases create`.
