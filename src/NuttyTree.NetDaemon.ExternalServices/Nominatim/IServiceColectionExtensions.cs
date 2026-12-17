using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Refit;

namespace NuttyTree.NetDaemon.ExternalServices.Nominatim;

public static class IServiceColectionExtensions
{
    public static IServiceCollection AddNominatim(this IServiceCollection services)
    {
        // Nominatim requires a User-Agent that identifies the application
        services.AddRefitGeneratedClient<INominatimApi>(NominatimJsonContext.Default)
            .AddDefaultRetryPolicy()
            .ConfigureHttpClient(client =>
            {
                client.BaseAddress = new Uri("https://nominatim.openstreetmap.org");
                client.DefaultRequestHeaders.Clear();
                client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("NuttyTree.NetDaemon", "1.0"));
                client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(+https://github.com/nuttytree/nuttytree-netdaemon)"));
            });

        return services.AddTransient<IAddressGeocoder, NominatimGeocoder>();
    }
}
