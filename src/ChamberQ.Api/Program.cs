using System.Net;
using ChamberQ.Api.Endpoints;
using ChamberQ.Api.Http;
using ChamberQ.Application;
using ChamberQ.Application.Abstractions;
using ChamberQ.Infrastructure;
using ChamberQ.Infrastructure.Identity;
using ChamberQ.Infrastructure.Persistence;
using ChamberQ.Infrastructure.Realtime;
using ChamberQ.Infrastructure.Seeding;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// ---- Application, infrastructure, real-time ----
builder.Services.AddApplication();
builder.Services.AddInfrastructure(config);
builder.Services.AddRealtime(config);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<HttpCurrentUser>();
builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<HttpCurrentUser>());
builder.Services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<HttpCurrentUser>());

// The Worker process normally runs the outbox and periodic jobs; locally they can run in this process.
if (config.GetValue<bool>("Worker:InProcess"))
{
    builder.Services.AddBackgroundProcessing();
}

// ---- Identity and cookies (ADR-008: same-origin cookies, no tokens in the browser) ----
builder.Services
    .AddIdentity<AppUser, IdentityRole<Guid>>(o =>
    {
        o.Password.RequiredLength = 12;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.User.RequireUniqueEmail = false;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders()
    .AddClaimsPrincipalFactory<ChamberClaimsFactory>();

builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(5));
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "chamberq.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.ExpireTimeSpan = TimeSpan.FromHours(12);
    o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
});
builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = WebSecurity.XsrfHeader;
    o.Cookie.Name = "chamberq.af";
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
// Cookie-encryption keys live in PostgreSQL so every replica shares them. Outside Development they must
// also be encrypted at rest with a certificate; the app refuses to start without one.
var dataProtection = builder.Services.AddDataProtection().PersistKeysToDbContext<AppDbContext>().SetApplicationName("ChamberQ");
if (config["DataProtection:CertificatePath"] is { Length: > 0 } certificatePath)
{
    dataProtection.ProtectKeysWithCertificate(LoadDataProtectionCertificate(certificatePath, config["DataProtection:CertificatePassword"]));
}
else if (!builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("Set DataProtection:CertificatePath so cookie-encryption keys are encrypted at rest.");
}
builder.Services.AddChamberAuthorization();
builder.Services.AddChamberRateLimits();

// ---- HTTP plumbing ----
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

// ---- Behind a reverse proxy / load balancer ----
// Trust X-Forwarded-For/Proto only from the proxies named in configuration (ReverseProxy:KnownProxies as IPs,
// ReverseProxy:KnownNetworks as CIDR ranges). Without it every client would share the proxy's IP, so one person
// could use up the per-IP sign-in limits for everyone, and HTTPS would look like HTTP. Unconfigured, only
// loopback is trusted, so a client on the internet can never spoof its address with these headers.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = 1;
    foreach (var ip in config.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [])
    {
        o.KnownProxies.Add(IPAddress.Parse(ip));
    }

    foreach (var cidr in config.GetSection("ReverseProxy:KnownNetworks").Get<string[]>() ?? [])
    {
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(cidr));
    }
});

var app = builder.Build();

if (app.Environment.IsDevelopment() && config.GetValue<bool>("Database:MigrateAndSeedOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<DevDataSeeder>().SeedAsync(CancellationToken.None);
    await scope.ServiceProvider.GetRequiredService<DemoHistorySeeder>().SeedAsync(CancellationToken.None);
    await scope.ServiceProvider.GetRequiredService<MarketplaceSeeder>().SeedAsync(CancellationToken.None);
}

app.UseForwardedHeaders(); // first, so rate limits, HTTPS checks and audit IPs see the real client
app.UseExceptionHandler();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseSecurityHeaders();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UsePasswordChangeGate();
app.UseRateLimiter();
app.UseApiAntiforgery();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") });
app.MapAuthEndpoints();
app.MapPatientEndpoints();
app.MapChamberEndpoints();
app.MapPushEndpoints();
app.MapAccountEndpoints();
app.MapAdminEndpoints();
app.MapMarketplaceEndpoints();
app.MapHub<QueueHub>("/hubs/queue");

// Unknown API routes are real 404s; everything else is the PWA's client-side routing.
app.Map("/api/{**rest}", () => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Not found."));
app.MapFallbackToFile("index.html");

await app.RunAsync();

// PKCS#12 (.pfx/.p12) or PEM (certificate + private key in one text file, which hosts with text-only secret
// files can store). A PEM key may be encrypted; the password then decrypts it.
static System.Security.Cryptography.X509Certificates.X509Certificate2 LoadDataProtectionCertificate(string path, string? password)
{
    if (!path.EndsWith(".pem", StringComparison.OrdinalIgnoreCase))
    {
        return System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12FromFile(path, password);
    }

    var pem = string.IsNullOrEmpty(password)
        ? System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPemFile(path)
        : System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromEncryptedPemFile(path, password);
    if (!pem.HasPrivateKey)
    {
        throw new InvalidOperationException("DataProtection certificate PEM must contain the private key.");
    }

    return pem;
}

/// <summary>Exposed for integration tests (WebApplicationFactory).</summary>
public partial class Program;
