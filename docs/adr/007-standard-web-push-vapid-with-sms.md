# ADR-007: Standard Web Push (VAPID) with SMS escalation for 'called'

- **Status:** Accepted (2026-12-01)
- **Rejected alternatives:** Firebase Cloud Messaging SDK; SMS only

## Context and decision

Works with the PWA when it is closed, across Chrome, Edge, Firefox and Safari, with no vendor SDK. Subscription endpoints are restricted to known push services to prevent SSRF.

## Consequences

- **Trade-off accepted:** Push services give no delivery receipt, so the service worker acknowledges and unacknowledged calls escalate to SMS after 60 s
- **Revisit when:** A native shell is added: add an FCM/APNs channel adapter
