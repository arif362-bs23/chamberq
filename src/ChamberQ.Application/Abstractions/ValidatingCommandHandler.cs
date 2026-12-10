using ChamberQ.Domain.Common;
using FluentValidation;

namespace ChamberQ.Application.Abstractions;

/// <summary>
/// Wraps every command handler: a command with a validator is validated before the handler runs,
/// whichever entry point sent it (HTTP, hub or job). Registered automatically for all handlers.
/// </summary>
public sealed class ValidatingCommandHandler<TCommand, TResult>(
    ICommandHandler<TCommand, TResult> inner,
    IEnumerable<IValidator<TCommand>> validators) : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    public async Task<Result<TResult>> HandleAsync(TCommand command, CancellationToken ct)
    {
        foreach (var validator in validators)
        {
            var validation = await validator.ValidateAsync(command, ct);
            if (!validation.IsValid)
            {
                return Error.Validation("validation.failed", string.Join(" ", validation.Errors.Select(e => e.ErrorMessage).Distinct()));
            }
        }

        return await inner.HandleAsync(command, ct);
    }
}
