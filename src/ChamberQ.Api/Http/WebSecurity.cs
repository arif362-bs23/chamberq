using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.RateLimiting;

namespace ChamberQ.Api.Http;

public static class WebSecurity
{
    // App-specific name: cookies are shared by every app on the same host (all localhost ports, or a
    // shared parent domain), and frameworks such as Laravel also write a cookie called "XSRF-TOKEN".
    public const string XsrfCookie = "chamberq.xsrf";
    public const string XsrfInvalidCode = "auth.xsrf_invalid";
    public const string XsrfHeader = "X-XSRF-TOKEN";
    public const string OtpRequestPolicy = "otp-request";
    public const string OtpVerifyPolicy = "otp-verify";
    public const string LoginPolicy = "staff-login";
    public const string SignupPolicy = "signup";

    private const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; " +
        "connect-src 'self'; worker-src 'self'; manifest-src 'self'; frame-ancestors 'none'; base-uri 'self'; " +
        "form-action 'self'; object-src 'none'";

    /// <summary>Headers for every response: the PWA and the API share one origin, so one policy covers both.</summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(self), payment=()";
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                // API responses hold personal data (and, when creating staff, one-time passwords): never cache them.
                // An endpoint may set its own policy (the profile photo does).
                context.Response.OnStarting(() =>
                {
                    if (!context.Response.Headers.ContainsKey("Cache-Control"))
                    {
                        context.Response.Headers.CacheControl = "no-store";
                    }

                    return Task.CompletedTask;
                });
            }

            await next();
        });

    /// <summary>
    /// Every state-changing /api request must carry the XSRF header that matches the antiforgery cookie.
    /// The only exception is the service worker's push acknowledgement, which cannot read cookies;
    /// it is harmless (it can only stop an SMS) and the auth cookie is SameSite=Strict anyway.
    /// </summary>
    public static IApplicationBuilder UseApiAntiforgery(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            var unsafeMethod = !(HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)
                || HttpMethods.IsOptions(request.Method) || HttpMethods.IsTrace(request.Method));
            var exempt = request.Path.StartsWithSegments("/api/notifications") && request.Path.Value!.EndsWith("/ack", StringComparison.Ordinal);

            if (unsafeMethod && request.Path.StartsWithSegments("/api") && !exempt)
            {
                var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
                if (!await antiforgery.IsRequestValidAsync(context))
                {
                    // The code lets the app fetch a fresh token and retry once, without bothering the user.
                    await TypedResults.Problem(title: "Your session token is missing or expired. Reload the page and try again.",
                        statusCode: StatusCodes.Status400BadRequest,
                        extensions: new Dictionary<string, object?> { ["code"] = XsrfInvalidCode }).ExecuteAsync(context);
                    return;
                }
            }

            await next();
        });

    /// <summary>
    /// Accounts created or reset by an admin carry a one-time password. Until it is changed, the only
    /// things such a session may do are read who it is, change the password or sign out.
    /// </summary>
    public static IApplicationBuilder UsePasswordChangeGate(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var path = context.Request.Path;
            var gated = context.User.HasClaim(ChamberQ.Infrastructure.Identity.ChamberClaims.MustChangePassword, "true")
                && (path.StartsWithSegments("/api") || path.StartsWithSegments("/hubs"))
                && !path.StartsWithSegments("/api/auth")
                && !path.StartsWithSegments("/api/me/password")
                && !path.StartsWithSegments("/api/push/public-key");
            if (gated)
            {
                await TypedResults.Problem(title: "Choose a new password before continuing.", statusCode: StatusCodes.Status403Forbidden,
                    extensions: new Dictionary<string, object?> { ["code"] = "account.password_change_required" }).ExecuteAsync(context);
                return;
            }

            await next();
        });

    /// <summary>Issues the readable XSRF cookie that Angular echoes back as a header.</summary>
    public static void IssueXsrfToken(HttpContext context, ClaimsPrincipal? principal = null)
    {
        if (principal is not null)
        {
            context.User = principal; // tokens are bound to the user they are issued for
        }

        var tokens = context.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(context);
        context.Response.Cookies.Append(XsrfCookie, tokens.RequestToken!, new CookieOptions
        {
            HttpOnly = false,
            // Always Secure outside Development, like the auth cookie, even if a proxy misreports the scheme.
            Secure = context.Request.IsHttps || !context.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment(),
            SameSite = SameSiteMode.Strict,
            Path = "/",
        });
    }

    public static IServiceCollection AddChamberRateLimits(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetFixedWindowLimiter(PartitionKey(context),
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = 600, Window = TimeSpan.FromMinutes(1) }));

            AddIpPolicy(options, OtpRequestPolicy, permits: 5, window: TimeSpan.FromMinutes(10));
            AddIpPolicy(options, OtpVerifyPolicy, permits: 10, window: TimeSpan.FromMinutes(10));
            AddIpPolicy(options, LoginPolicy, permits: 10, window: TimeSpan.FromMinutes(5));
            AddIpPolicy(options, SignupPolicy, permits: 5, window: TimeSpan.FromHours(1));
        });

    private static void AddIpPolicy(RateLimiterOptions options, string name, int permits, TimeSpan window) =>
        options.AddPolicy(name, context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window }));

    private static string PartitionKey(HttpContext context) =>
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
