using Gefvert.Cfgc.Diagnostics;

namespace Gefvert.Cfgc.Model;

/// <summary>An include directive in a definition file.</summary>
internal sealed record IncludeReference(string Path, SourceLocation? Location);

/// <summary>
/// A parsed definition (<c>.def.*</c>) or compiled (<c>.config.*</c>) file: a set of environments,
/// each one a section of configuration.
/// </summary>
internal sealed class ConfigDocument
{
    public const string DefaultEnvironment = "default";
    public const string IncludeKey = "include";
    public const string LockedKey = "locked";

    public string? SourcePath { get; init; }

    public List<IncludeReference> Includes { get; } = [];

    /// <summary>For a locked file, the environment it was locked to. All values are then in <c>default</c>.</summary>
    public string? LockedEnvironment { get; set; }

    public OrderedMap<ConfigSection> Environments { get; } = new();

    public bool IsLocked => LockedEnvironment != null;

    public ConfigSection GetOrAddEnvironment(string name)
    {
        if (Environments.TryGetValue(name, out var section))
            return section;

        section = new ConfigSection();
        Environments.TryAdd(name, section);
        return section;
    }

    /// <summary>Environment names in output order: <c>default</c> first, then the rest in order of appearance.</summary>
    public IEnumerable<string> OrderedEnvironmentNames()
    {
        var def = Environments.GetOriginalKey(DefaultEnvironment);
        if (def != null)
            yield return def;

        foreach (var name in Environments.Keys)
            if (!IsDefault(name))
                yield return name;
    }

    public static bool IsDefault(string name) =>
        string.Equals(name, DefaultEnvironment, StringComparison.OrdinalIgnoreCase);
}
