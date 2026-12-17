using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;

namespace NuttyTree.NetDaemon.ExternalServices.Nominatim;

public sealed class AddressLocation
{
    public string? Name { get; set; }

    public LocationCoordinates Location { get; set; } = new LocationCoordinates();
}
