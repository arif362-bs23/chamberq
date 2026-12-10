using ChamberQ.Application.Abstractions;
using ChamberQ.Application.Eta;
using ChamberQ.Application.Notifications;
using ChamberQ.Application.Queue;
using ChamberQ.Application.Security;
using ChamberQ.Domain.Queue;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace ChamberQ.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(PacePolicy.Default);
        services.AddSingleton(new NotificationOptions());
        services.AddSingleton<IQueueEtaCalculator, QueueEtaCalculator>();

        services.AddScoped<SessionAccess>();
        services.AddScoped<SessionOperator>();
        services.AddScoped<QueueViewService>();
        services.AddScoped<NotificationPlanner>();
        services.AddScoped<NotificationDispatcher>();
        services.AddScoped<QueueEventProcessor>();
        services.AddScoped<ActiveSessionBroadcaster>();
        services.AddScoped<Admin.AuditTrail>();
        services.AddScoped<Admin.TenantCalendar>();
        services.AddScoped<Admin.ReportData>();
        services.AddScoped<Admin.SessionScheduler>();
        services.AddScoped<Admin.SessionHousekeeping>();
        services.AddScoped<Billing.Entitlements>();
        services.AddScoped<Billing.BillingCycleService>();
        services.AddScoped<Doctors.DoctorDirectory>();

        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, ServiceLifetime.Singleton, includeInternalTypes: true);
        RegisterHandlers(services);
        return services;
    }

    private static void RegisterHandlers(IServiceCollection services)
    {
        var types = typeof(DependencyInjection).Assembly.GetTypes().Where(t => t is { IsAbstract: false, IsInterface: false, IsGenericTypeDefinition: false });
        foreach (var type in types)
        {
            foreach (var contract in type.GetInterfaces().Where(i => i.IsGenericType))
            {
                var definition = contract.GetGenericTypeDefinition();
                if (definition == typeof(IQueryHandler<,>))
                {
                    services.AddScoped(contract, type);
                }
                else if (definition == typeof(ICommandHandler<,>))
                {
                    // Commands always go through validation first.
                    services.AddScoped(type);
                    var decorator = typeof(ValidatingCommandHandler<,>).MakeGenericType(contract.GetGenericArguments());
                    services.AddScoped(contract, sp => ActivatorUtilities.CreateInstance(sp, decorator, sp.GetRequiredService(type)));
                }
            }
        }
    }
}
