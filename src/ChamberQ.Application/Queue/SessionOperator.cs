using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Security;
using ChamberQ.Domain.Common;
using ChamberQ.Domain.Queue;

namespace ChamberQ.Application.Queue;

/// <summary>
/// The one path every staff queue command takes: authorize against the session, then run the
/// action under the session lock. Handlers stay a few lines long and cannot skip a step.
/// </summary>
public sealed class SessionOperator(ICurrentUser user, SessionAccess access, ISessionWorkspace workspace)
{
    public async Task<Result<T>> RunAsync<T>(Guid sessionId, Func<ConsultationSession, Task<Result<T>>> action, CancellationToken ct)
    {
        if (!await access.CanOperateAsync(user.RequiredUserId, sessionId, ct))
        {
            return QueueErrors.SessionNotFound;
        }

        return await workspace.ExecuteAsync(sessionId, action, ct);
    }

    public Task<Result<Done>> RunAsync(Guid sessionId, Func<ConsultationSession, Result> action, CancellationToken ct) =>
        RunAsync<Done>(sessionId, session =>
        {
            var result = action(session);
            return Task.FromResult<Result<Done>>(result.IsSuccess ? Done.Value : result.Error!);
        }, ct);
}
