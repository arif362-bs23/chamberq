# ADR-001: Modular monolith with a separate Worker process

- **Status:** Accepted (2026-12-01)
- **Rejected alternatives:** Microservices; a single process

## Context and decision

At about 2 queue events a second (capacity model, architecture §2), microservices add network hops, distributed transactions and operational cost without adding capacity. Splitting the Worker from the API keeps real-time connections and slow external calls (push, SMS) apart.

## Consequences

- **Trade-off accepted:** Shared deployment cadence across modules
- **Revisit when:** Teams exceed about 3 squads, or one module needs its own scaling or release cycle
