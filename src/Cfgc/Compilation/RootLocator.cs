namespace Gefvert.Cfgc.Compilation;

/// <summary>
/// Finds the root directory used by <c>$/</c> include paths: the nearest parent containing a file named
/// <c>ROOT</c>, or failing that, the nearest parent containing a <c>.sln</c> or <c>.slnx</c> file.
/// </summary>
internal sealed class RootLocator
{
    public const string RootMarkerFile = "ROOT";

    private readonly Dictionary<string, string?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public string? FindRoot(string startDirectory)
    {
        var start = Path.GetFullPath(startDirectory);
        if (_cache.TryGetValue(start, out var cached))
            return cached;

        var result = FindUpwards(start, dir => File.Exists(Path.Combine(dir, RootMarkerFile)))
            ?? FindUpwards(start, ContainsSolution);

        _cache[start] = result;
        return result;
    }

    private static string? FindUpwards(string start, Func<string, bool> predicate)
    {
        for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
            if (dir.Exists && predicate(dir.FullName))
                return dir.FullName;

        return null;
    }

    private static bool ContainsSolution(string dir) =>
        Directory.EnumerateFiles(dir, "*.sln").Any() || Directory.EnumerateFiles(dir, "*.slnx").Any();
}
