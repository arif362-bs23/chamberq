# ADR-003: Angular PWA for all users

- **Status:** Accepted (2026-12-01)
- **Rejected alternatives:** React SPA, Blazor WebAssembly, Blazor Server/Auto, native apps

## Context and decision

Weighted comparison in architecture §5: first-party service worker and push support, small first load on mid-range Android, an opinionated structure for a growing team, and existing team skills.

## Consequences

- **Trade-off accepted:** Steeper learning curve than React; the service worker is extended for push acknowledgements
- **Revisit when:** iPhone push opt-in stays below 40%: add a Capacitor native shell
