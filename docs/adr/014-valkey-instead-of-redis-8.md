# ADR-014: Valkey instead of Redis 8

- **Status:** Accepted (2026-12-01)
- **Rejected alternatives:** Redis 8 (AGPL/SSPL/RSAL)

## Context and decision

BSD licence avoids copyleft review. Only needed when more than one process serves clients.

## Consequences

- **Trade-off accepted:** None functionally; protocol-compatible
- **Revisit when:** The organisation standardises on a managed Redis service
