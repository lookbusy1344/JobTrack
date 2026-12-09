# ADR 0073: Awaiting Progress joins the blocked set once and keeps prerequisite statistics current

**Status:** Accepted
**Date:** 2026-12-09
**Relates to:** ADR 0052 (Awaiting Progress sorts and filters blocked jobs), ADR 0072 (PostgreSQL JIT
off).

## Context

ADR 0072 turned JIT off because the Awaiting Progress candidate query's estimated cost reached about
4×10⁸. Two separate faults produce that figure.

1. **Per-row subplan costing.** The candidate query ordered by `EXISTS (… job_node_blocked() …)` and,
   with `ExcludeBlocked`, filtered by a second `NOT EXISTS` over the same function. PostgreSQL
   executes the ordering `EXISTS` as one hashed subplan, but charges the blocked set's full cost once
   per candidate row. On the realistic combined tree with an analysed, empty `job_prerequisite`,
   3,545 candidate rows × ~885 gave a total of 3.1×10⁶; the actual subplan ran once in 0.02 ms.
2. **Missing statistics.** Autovacuum analyses a table only after 50 changed rows plus 10% of its
   size. `job_prerequisite` is small, so it can stay unanalysed indefinitely. The planner then
   assumes ten pages (about 1,850 rows). The recursive union in `job_node_blocked()` multiplies its
   seed by about ten per level, so the blocked set is estimated at 1.4M rows, more than every row in
   `job_node` (193,570). Inside the function, that estimate picks a hash join over a full `job_node`
   scan for each recursive step.

With 88 analysed prerequisite edges the estimate is 67,619 rows against 10,226 actual. The recursive
heuristic remains, but with current statistics it overestimates by a small factor, and an
overestimate of the build side of a hash join does not change the join choice.

## Decision

1. `PostgreSqlAwaitingProgressQueryPort` LEFT JOINs the blocked set once. Readiness ordering reads
   `blocked IS NOT NULL`; `ExcludeBlocked` filters `blocked IS NULL` on the same join. The join
   cannot duplicate a candidate, since `job_node_blocked()` returns each id once (`UNION`).
2. Schema version `0032_job-prerequisite-statistics.sql` sets `autovacuum_analyze_threshold = 0` on
   `job_prerequisite`, so any change makes it eligible for autoanalyse, and runs `ANALYZE` once at
   deployment.
3. `FullTableHierarchyLoadPerformanceTests
   .Awaiting_progress_candidate_query_plans_below_the_jit_threshold_and_evaluates_the_blocked_set_once`
   plans the candidate query with its real parameters on the realistic combined tree. It asserts an
   estimated total cost below PostgreSQL's default `jit_above_cost` (100,000) for both
   `ExcludeBlocked` values, and a single `job_node_blocked()` call in the command text.

## Consequences

- The candidate query's estimated cost falls from 3.7×10⁸ to 1.9×10⁴. Each change alone leaves it
  above the threshold: 1.6×10⁵ with the join and no statistics, 3.1×10⁶ with statistics and the
  correlated `EXISTS`.
- Measured with `scripts/perf-test.sh` on PostgreSQL 19: the default page drops from 102 ms to 37 ms,
  the root-scoped page from 127 ms to 41 ms, the every-leaf-Waiting load from 919 ms to 847 ms.
- JIT stays off (ADR 0072). The candidate query no longer depends on it.
- Autoanalyse on `job_prerequisite` runs more often. The table is small, so each run is cheap.
- The recursive-union estimate is a PostgreSQL heuristic and stays inexact. A future query that
  joins `job_node_blocked()` with a nested loop, or uses its estimate to size anything, needs its own
  plan check.
