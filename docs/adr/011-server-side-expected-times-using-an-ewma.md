# ADR-011: Server-side expected times using an EWMA pace, recalculated on events plus a 60-second ticker

- **Status:** Accepted (2026-12-01)
- **Rejected alternatives:** Client-side calculation; ML prediction

## Context and decision

One calculator (QueueEtaCalculator) feeds REST, hub broadcasts, the ticker and notification text. Actual durations are clamped before learning.

## Consequences

- **Trade-off accepted:** Simple model, less accurate on unusual days
- **Revisit when:** Accuracy target QA-8 missed for 2 consecutive months
