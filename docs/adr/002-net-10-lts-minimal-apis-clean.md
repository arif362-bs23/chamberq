# ADR-002: .NET 10 LTS, minimal APIs, Clean Architecture with feature folders

- **Status:** Accepted (2026-12-01)
- **Rejected alternatives:** Controllers with an n-tier layout

## Context and decision

LTS gives three years of support. Minimal API endpoint groups keep HTTP mapping thin; rules live in the Domain and use cases in Application. Layer rules are enforced by tests/ChamberQ.Architecture.Tests.

## Consequences

- **Trade-off accepted:** Engineers must learn the slice conventions
- **Revisit when:** Before .NET 10 support ends (November 2028): upgrade to the next LTS
