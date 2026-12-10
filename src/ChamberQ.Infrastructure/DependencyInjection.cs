using ChamberQ.Application.Abstractions;
using ChamberQ.Infrastructure.Identity;
using ChamberQ.Infrastructure.Jobs;
using ChamberQ.Infrastructure.Persistence;
using ChamberQ.Infrastructure.Push;
using ChamberQ.Infrastructure.Realtime;
using ChamberQ.Infrastructure.Seeding;
using ChamberQ.Infrastructure.Sms;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ChamberQ.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var connectionString = config.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is not set (run scripts/dev-setup.sh).");

        services.AddScoped<DomainEventOutboxInterceptor>();
        services.AddDbContext<AppDbContext>((sp, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(3))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetRequiredService<DomainEventOutboxInterceptor>()));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<ISessionWorkspace, SessionWorkspace>();
        services.AddScoped<ITransactionRunner, TransactionRunner>();
        services.AddScoped<IStaffAccounts, StaffAccounts>(); // needs Identity: registered by the API host
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<OtpService>();
        services.AddScoped<DevDataSeeder>();
        services.AddScoped<DemoHistorySeeder>();
        services.AddScoped<MarketplaceSeeder>();
        services.AddSingleton<ISmsSender, DevSmsSender>();
        services.AddScoped<IRealtimePublisher, SignalRRealtimePublisher>();

        var billing = config.GetSection("Billing").Get<ChamberQ.Application.Billing.BillingOptions>() ?? new();
        services.AddSingleton(new ChamberQ.Application.Billing.PlanCatalog(billing));

        services.AddOptions<SecurityOptions>().Bind(config.GetSection("Security"))
            .Validate(o => IsStrongKey(o.HashingKey), "Security:HashingKey must be a base64 secret of at least 32 bytes.")
            .ValidateOnStart();

        AddWebPush(services, config);
        return services;
    }

    /// <summary>SignalR, with a Valkey/Redis backplane when one is configured (needed for more than one replica).</summary>
    public static IServiceCollection AddRealtime(this IServiceCollection services, IConfiguration config)
    {
        var signalR = services.AddSignalR(o =>
        {
            o.MaximumReceiveMessageSize = 8 * 1024;
            o.EnableDetailedErrors = false;
        }).AddJsonProtocol(o =>
            o.PayloadSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
        if (config.GetConnectionString("Valkey") is { Length: > 0 } valkey)
        {
            signalR.AddStackExchangeRedis(valkey, o => o.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal("chamberq"));
        }

        return services;
    }

    public static IServiceCollection AddBackgroundProcessing(this IServiceCollection services)
    {
        services.AddHostedService<OutboxProcessor>();
        services.AddHostedService<PeriodicJobs>();
        return services;
    }

    private static void AddWebPush(IServiceCollection services, IConfiguration config)
    {
        services.Configure<VapidOptions>(config.GetSection("Vapid"));
        var vapid = config.GetSection("Vapid").Get<VapidOptions>() ?? new VapidOptions();
        if (!vapid.IsConfigured)
        {
            services.AddSingleton<IPushSender, DisabledPushSender>();
            return;
        }

        services.AddHttpClient(nameof(PushServiceClient));
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<VapidOptions>>().Value;
            return new PushServiceClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(PushServiceClient)))
            {
                DefaultAuthentication = new VapidAuthentication(options.PublicKey, options.PrivateKey) { Subject = options.Subject },
            };
        });
        services.AddSingleton<IPushSender, WebPushSender>();
    }

    private static bool IsStrongKey(string value)
    {
        try
        {
            return Convert.FromBase64String(value).Length >= 32;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
