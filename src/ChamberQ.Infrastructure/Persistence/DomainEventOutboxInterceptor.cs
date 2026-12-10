using System.Text.Json;
using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Audit;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Queue;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ChamberQ.Infrastructure.Persistence;

/// <summary>
/// Writes every raised domain event to the outbox in the same SaveChanges (and so the same
/// transaction) as the state change. A crash can never leave "called" without its notification.
/// Queue events are also recorded as activity history, with the user who caused them.
/// </summary>
public sealed class DomainEventOutboxInterceptor(TimeProvider clock, ICurrentUser user) : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context)
        {
            Collect(context);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } context)
        {
            Collect(context);
        }

        return base.SavingChanges(eventData, result);
    }

    private void Collect(DbContext context)
    {
        var aggregates = context.ChangeTracker.Entries<AggregateRoot>()
            .Select(e => e.Entity)
            .Where(a => a.DomainEvents.Count > 0)
            .ToList();

        foreach (var aggregate in aggregates)
        {
            foreach (var domainEvent in aggregate.DomainEvents)
            {
                context.Set<OutboxMessage>().Add(new OutboxMessage
                {
                    Type = domainEvent.GetType().FullName!,
                    Payload = JsonSerializer.Serialize(domainEvent, domainEvent.GetType()),
                    OccurredAt = clock.GetUtcNow(),
                });

                if (domainEvent is ISessionEvent sessionEvent && aggregate is ITenantOwned owned)
                {
                    context.Set<QueueActivity>().Add(new QueueActivity(owned.TenantId, sessionEvent.SessionId,
                        SessionEvents.EntryOf(sessionEvent), domainEvent.GetType().Name, user.UserId, domainEvent.OccurredAt));
                }
            }

            aggregate.ClearDomainEvents();
        }
    }
}
