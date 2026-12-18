using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using NuttyTree.NetDaemon.Application.Announcements;
using NuttyTree.NetDaemon.Application.AppointmentReminders;
using NuttyTree.NetDaemon.Application.ElectronicsTime.Extensions;
using NuttyTree.NetDaemon.ExternalServices.Nominatim;
using NuttyTree.NetDaemon.Infrastructure.Database;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant;
using NuttyTree.NetDaemon.Infrastructure.RateLimiting;
using NuttyTree.NetDaemon.Infrastructure.Scheduler;

namespace NuttyTree.NetDaemon.Application;

public static class IServiceCollectionExtensions
{
    public static IServiceCollection AddApplications(this IServiceCollection services)
    {
        // Applications
        services
            .AddAppsFromAssembly(Assembly.GetExecutingAssembly())
            .AddAnnouncementsService()
            .AddAppointmentRemindersApp()
            .AddElectronicsTimeApp();

        // External Services
        services
            .AddNominatim();

        // Infrastructure
        services
            .AddDatabase()
            .AddDistributedCache()
            .AddHomeAssistantEntitiesAndServices()
            .AddGoogleTravelTimes()
            .AddRateLimiter()
            .AddTaskScheduler();

        return services;
    }
}
