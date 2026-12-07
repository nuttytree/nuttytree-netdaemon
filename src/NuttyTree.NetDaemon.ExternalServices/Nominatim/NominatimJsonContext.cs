using System.Text.Json.Serialization;

namespace NuttyTree.NetDaemon.ExternalServices.Nominatim;

// Refit's generated clients don't use reflection so they need type metadata for every response type
[JsonSerializable(typeof(List<NominatimPlace>))]
internal sealed partial class NominatimJsonContext : JsonSerializerContext
{
}
