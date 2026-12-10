# ADR-005: Transactional outbox table as the internal event queue

- **Status:** Accepted (2026-12-01)
- **Rejected alternatives:** RabbitMQ, Kafka, Azure Service Bus; publishing directly after commit

## Context and decision

Domain events are written in the same transaction as the state change (DomainEventOutboxInterceptor), so a crash can never leave a patient called but not notified.

## Consequences

- **Trade-off accepted:** Polling adds up to 250 ms; throughput limited to a few thousand messages a second
- **Revisit when:** Sustained load above 500 messages a second, or other systems need events: add a broker relay
