using System.Text.Json.Serialization;

namespace NuttyTree.NetDaemon.ExternalServices.Nominatim;

internal sealed class NominatimAddress
{
    [JsonPropertyName("postcode")]
    public string? Postcode { get; set; }
}
