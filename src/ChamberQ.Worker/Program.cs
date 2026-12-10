using ChamberQ.Application;
using ChamberQ.Application.Abstractions;
using ChamberQ.Infrastructure;
using ChamberQ.Infrastructure.Identity;

// The Worker runs the outbox processor and periodic jobs (ADR-001). It reaches browsers through the
// SignalR backplane, so it needs ConnectionStrings:Valkey when the API runs in a separate process.
var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddRealtime(builder.Configuration);
builder.Services.AddSingleton<SystemContext>();
builder.Services.AddSingleton<ICurrentUser>(sp => sp.GetRequiredService<SystemContext>());
builder.Services.AddSingleton<ICurrentTenant>(sp => sp.GetRequiredService<SystemContext>());
builder.Services.AddBackgroundProcessing();

await builder.Build().RunAsync();
