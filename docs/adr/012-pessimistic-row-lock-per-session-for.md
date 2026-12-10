# ADR-012: Pessimistic row lock per session for queue commands, plus intent checks

- **Status:** Accepted (2026-12-01)
- **Rejected alternatives:** Optimistic concurrency on the session row

## Context and decision

Optimistic concurrency would make the doctor's tap fail during a booking burst. expectedCurrentId rejects actions based on a stale screen (409 queue.stale_view).

## Consequences

- **Trade-off accepted:** Commands on one session run one at a time (milliseconds each)
- **Revisit when:** A single session needs more than 50 writes a second
