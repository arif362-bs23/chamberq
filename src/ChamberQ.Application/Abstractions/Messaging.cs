using ChamberQ.Domain.Common;

namespace ChamberQ.Application.Abstractions;

public interface ICommand<TResult>;

public interface IQuery<TResult>;

/// <summary>One use case. Handlers are found by assembly scan; no mediator library needed (ADR-013).</summary>
public interface ICommandHandler<in TCommand, TResult> where TCommand : ICommand<TResult>
{
    Task<Result<TResult>> HandleAsync(TCommand command, CancellationToken ct);
}

public interface IQueryHandler<in TQuery, TResult> where TQuery : IQuery<TResult>
{
    Task<Result<TResult>> HandleAsync(TQuery query, CancellationToken ct);
}

/// <summary>Placeholder result for commands that return nothing but success or an error.</summary>
public sealed record Done
{
    public static Done Value { get; } = new();
}
