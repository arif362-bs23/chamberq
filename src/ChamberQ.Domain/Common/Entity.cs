namespace ChamberQ.Domain.Common;

/// <summary>Base entity. Ids are UUID v7: time-ordered (index-friendly) and not guessable.</summary>
public abstract class Entity
{
    public Guid Id { get; protected init; } = Guid.CreateVersion7();
}

public abstract class AggregateRoot : Entity
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents;

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);

    public void ClearDomainEvents() => _domainEvents.Clear();
}

public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}

/// <summary>Marks rows that belong to one organisation (tenant). Used for query filters.</summary>
public interface ITenantOwned
{
    Guid TenantId { get; }
}
