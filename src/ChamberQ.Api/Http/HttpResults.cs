using ChamberQ.Application.Abstractions;
using ChamberQ.Domain.Common;

namespace ChamberQ.Api.Http;

/// <summary>The one place a domain/application result becomes an HTTP response (RFC 9457 problem details).</summary>
public static class HttpResults
{
    public static IResult ToHttp<T>(this Result<T> result) =>
        result.IsSuccess
            ? result.Value is Done ? TypedResults.NoContent() : TypedResults.Ok(result.Value)
            : result.Error!.ToProblem();

    public static IResult ToProblem(this Error error) =>
        TypedResults.Problem(
            title: error.Message,
            statusCode: error.Type switch
            {
                ErrorType.Validation => StatusCodes.Status400BadRequest,
                ErrorType.NotFound => StatusCodes.Status404NotFound,
                ErrorType.Conflict => StatusCodes.Status409Conflict,
                ErrorType.Forbidden => StatusCodes.Status403Forbidden,
                _ => StatusCodes.Status400BadRequest,
            },
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });

    public static async Task<IResult> Send<TCommand, TResult>(this ICommandHandler<TCommand, TResult> handler, TCommand command,
        CancellationToken ct) where TCommand : ICommand<TResult> => (await handler.HandleAsync(command, ct)).ToHttp();

    public static async Task<IResult> Ask<TQuery, TResult>(this IQueryHandler<TQuery, TResult> handler, TQuery query,
        CancellationToken ct) where TQuery : IQuery<TResult> => (await handler.HandleAsync(query, ct)).ToHttp();
}
