using Microsoft.Extensions.DependencyInjection;

namespace NuttyTree.NetDaemon.Infrastructure.HomeAssistant
{
    public static class IServiceColectionExtensions
    {
        public static IServiceCollection AddHomeAssistantEntitiesAndServices(this IServiceCollection services)
        {
            return services
                .AddScoped<IEntities, Entities>()
                .AddScoped<IServices, Services>();
        }

        public static IServiceCollection AddGoogleTravelTimes(this IServiceCollection services)
        {
            services.AddOptions<GoogleTravelTimeOptions>()
                .BindConfiguration("GoogleTravelTime");

            return services.AddTransient<IGoogleTravelTimes, GoogleTravelTimes>();
        }
    }
}
