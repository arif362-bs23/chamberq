# ADR-008: Same-origin cookie authentication; no tokens in the browser

- **Status:** Accepted (2026-12-01)
- **Rejected alternatives:** JWT in localStorage; JWT in memory with refresh tokens

## Context and decision

HttpOnly, SameSite=Strict cookies cannot be read by injected script. Every state-changing /api request must carry the XSRF header (UseApiAntiforgery).

## Consequences

- **Trade-off accepted:** The API and PWA must be served from one origin
- **Revisit when:** Third-party clients need the API: issue OAuth tokens through a separate gateway
