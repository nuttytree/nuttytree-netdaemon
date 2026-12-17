using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;

namespace NuttyTree.NetDaemon.Infrastructure.HomeAssistant;

public interface IGoogleTravelTimes
{
    Task<TravelTime?> GetTravelTimeAsync(LocationCoordinates? fromLocation, LocationCoordinates? toLocation, DateTime arriveTime, double? expectedTravelMinutes = null);

    // The address is passed to Google as is, so it can be used when the address could not be converted to coordinates
    Task<TravelTime?> GetTravelTimeAsync(LocationCoordinates? fromLocation, string? toAddress, DateTime arriveTime, double? expectedTravelMinutes = null);
}
