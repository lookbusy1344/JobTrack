-- Schema version 0031 (PostgreSQL): turn JIT off for every session on this database (ADR 0072).
-- PostgreSQL 18 defaults jit to on; 19 defaults it to off. JobTrack's queries are short OLTP reads
-- whose planner cost estimates exceed jit_above_cost, so on 18 they pay 120-190 ms of JIT
-- compilation for no execution gain. ALTER DATABASE reaches sessions opened after deployment; SET
-- covers the deploying session itself. ALTER DATABASE takes no expression for the name, hence the
-- dynamic statement.

DO $$
BEGIN
    EXECUTE format('ALTER DATABASE %I SET jit = off', current_database());
END
$$;

SET jit = off;
