using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.SqlServer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace NuttyTree.NetDaemon.Infrastructure.Database;

public static class IServiceCollectionExtensions
{
    public static IServiceCollection AddDatabase(this IServiceCollection services)
    {
        return services
            .AddDbContext<NuttyDbContext>((serviceProvider, optionsBuilder) =>
            {
                var connectionString = serviceProvider.GetRequiredService<IConfiguration>().GetValue<string>("DatabaseConnection");
                optionsBuilder.UseSqlServer(connectionString);
            });
    }

    // An IDistributedCache for anything that is worth keeping between restarts, it is stored in the Cache table of the database
    public static IServiceCollection AddDistributedCache(this IServiceCollection services)
    {
        services.AddDistributedSqlServerCache(_ => { });
        services.AddOptions<SqlServerCacheOptions>()
            .Configure<IConfiguration>((options, configuration) =>
            {
                options.ConnectionString = configuration.GetValue<string>("DatabaseConnection");
                options.SchemaName = "dbo";
                options.TableName = "Cache";
            });

        return services;
    }
}
