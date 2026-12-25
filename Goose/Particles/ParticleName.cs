namespace Goose;

public static class ParticleName
{
    public const string PropertyKey = "particle";

    public static bool IsValid(string? name) =>
        name is { Length: > 0 }
        && name.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')
                          || c is '_' or '-' or '.');

    public static string? From(PropertiesDictionary properties)
    {
        if (properties.TryGetValue(PropertyKey, out var value) && value is string name)
            return IsValid(name) ? name : null;
        return null;
    }
}
