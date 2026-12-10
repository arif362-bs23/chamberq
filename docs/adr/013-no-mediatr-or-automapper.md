# ADR-013: No MediatR or AutoMapper

- **Status:** Accepted (2026-12-01)
- **Rejected alternatives:** MediatR, AutoMapper (commercially licensed since 2025)

## Context and decision

Handlers implement ICommandHandler/IQueryHandler and are registered by assembly scan; ValidatingCommandHandler runs FluentValidation for every command.

## Consequences

- **Trade-off accepted:** A small in-house handler registration and validation decorator to maintain
- **Revisit when:** Not expected
