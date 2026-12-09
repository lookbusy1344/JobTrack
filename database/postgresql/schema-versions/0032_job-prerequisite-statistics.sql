-- Schema version 0032 (PostgreSQL): keep planner statistics on job_prerequisite current (ADR 0073).
-- job_node_blocked() seeds its recursive descent from job_prerequisite. A table autovacuum has never
-- analysed is planned at a ten-page guess (about 1,850 rows); the recursive-union estimate multiplies
-- that past the size of job_node and sends the Awaiting Progress candidate query above
-- jit_above_cost. The table stays small, so the default threshold of 50 changed rows can leave it
-- unanalysed for its whole life. A zero threshold makes any change qualify; the scale factor still
-- governs a large table. ANALYZE records the current state at deployment.

ALTER TABLE job_prerequisite SET (autovacuum_analyze_threshold = 0);

ANALYZE job_prerequisite;
