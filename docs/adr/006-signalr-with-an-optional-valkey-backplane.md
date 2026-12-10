# ADR-006: SignalR with an optional Valkey backplane

- **Status:** Accepted (2026-12-01)
- **Rejected alternatives:** Server-Sent Events, client polling, Azure SignalR Service from day one

## Context and decision

Groups map naturally to 'everyone watching this session'. The backplane lets the Worker broadcast to clients connected to any API replica.

## Consequences

- **Trade-off accepted:** Sticky sessions or WebSocket-only at the ingress with several replicas
- **Revisit when:** More than 50k connections: move to Azure SignalR Service or dedicated hub nodes
