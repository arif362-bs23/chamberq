# ADR-004: PostgreSQL

- **Status:** Accepted (2026-12-01)
- **Rejected alternatives:** SQL Server, MySQL, a document database

## Context and decision

Free, and strong on the concurrency features this design uses: row locks, SKIP LOCKED, partial unique indexes, advisory locks.

## Consequences

- **Trade-off accepted:** The team needs PostgreSQL operations skills
- **Revisit when:** Client mandates SQL Server: EF Core keeps porting cost moderate
