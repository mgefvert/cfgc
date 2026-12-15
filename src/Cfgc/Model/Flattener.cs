namespace Gefvert.Cfgc.Model;

/// <summary>A leaf value with its full <c>IConfiguration</c> key (e.g. <c>ConnectionStrings:Main</c>, <c>Hosts:0</c>).</summary>
internal readonly record struct FlatEntry(string Key, ConfigValue Value);

/// <summary>Converts a tree into flat <c>IConfiguration</c>-style keys.</summary>
internal static class Flattener
{
    public const char Separator = ':';

    public static List<FlatEntry> Flatten(ConfigSection section)
    {
        var result = new List<FlatEntry>();
        Flatten(section, null, result);
        return result;
    }

    private static void Flatten(ConfigNode node, string? prefix, List<FlatEntry> result)
    {
        switch (node)
        {
            case ConfigValue value when prefix != null:
                result.Add(new FlatEntry(prefix, value));
                break;

            case ConfigSection section:
                foreach (var (key, child) in section.Children)
                    Flatten(child, Combine(prefix, key), result);
                break;

            case ConfigList list:
                for (var i = 0; i < list.Items.Count; i++)
                    Flatten(list.Items[i], Combine(prefix, i.ToString(System.Globalization.CultureInfo.InvariantCulture)), result);
                break;
        }
    }

    public static string Combine(string? prefix, string key) => prefix == null ? key : prefix + Separator + key;

    /// <summary>The last segment of a key: <c>ConnectionStrings:Main</c> → <c>Main</c>.</summary>
    public static string LastSegment(string key)
    {
        var i = key.LastIndexOf(Separator);
        return i < 0 ? key : key[(i + 1)..];
    }
}
