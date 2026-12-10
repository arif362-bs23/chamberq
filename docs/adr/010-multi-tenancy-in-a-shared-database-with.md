# ADR-010: Multi-tenancy in a shared database with a tenant column and EF Core global query filters

- **Status:** Accepted (2026-12-01)
- **Rejected alternatives:** Database per tenant; schema per tenant

## Context and decision

The tenant id comes only from the authenticated staff principal. PostgreSQL row-level security is planned as a second line of defence (M3).

## Consequences

- **Trade-off accepted:** A noisy tenant can affect others
- **Revisit when:** A tenant needs contractual isolation or data residency: route it to a dedicated database
