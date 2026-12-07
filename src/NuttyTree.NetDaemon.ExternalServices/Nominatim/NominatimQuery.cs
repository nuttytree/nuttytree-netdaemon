namespace NuttyTree.NetDaemon.ExternalServices.Nominatim;

internal sealed record NominatimQuery(string Text, string? ExpectedZip);
