using System.Security.Claims;
using ChamberQ.Application.Abstractions;
using ChamberQ.Infrastructure.Identity;

namespace ChamberQ.Api.Http;

/// <summary>The signed-in user and their organisation, read from the auth cookie's claims only.</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser, ICurrentTenant
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public Guid? UserId =>
        Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    // The tenant always comes from the authenticated principal, never from request input.
    public Guid? TenantId =>
        Guid.TryParse(Principal?.FindFirstValue(ChamberClaims.TenantId), out var id) ? id : null;

    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
