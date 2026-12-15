namespace Gefvert.Cfgc.Compilation;

/// <summary>
/// Resolves relative paths case-insensitively on every operating system, reporting when the casing
/// does not match what is on disk. This catches casing mistakes on Windows before they break on Linux.
/// </summary>
internal static class PathResolver
{
    /// <summary>The result of resolving a path.</summary>
    /// <param name="FullPath">The resolved path, using the casing found on disk.</param>
    /// <param name="CasingMismatch">True if any part of the path had different casing on disk.</param>
    public sealed record Result(string FullPath, bool CasingMismatch);

    public static Result? Resolve(string baseDirectory, string relativePath)
    {
        var current = Path.GetFullPath(baseDirectory);
        var mismatch = false;

        if (Path.IsPathRooted(relativePath))
        {
            current = Path.GetPathRoot(Path.GetFullPath(relativePath))!;
            relativePath = relativePath[Path.GetPathRoot(relativePath)!.Length..];
        }

        var segments = relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment == ".")
                continue;

            if (segment == "..")
            {
                current = Path.GetDirectoryName(current) ?? current;
                continue;
            }

            if (!Directory.Exists(current))
                return null;

            var isLast = i == segments.Length - 1;
            var actual = FindEntry(current, segment, isLast);
            if (actual == null)
                return null;

            if (!string.Equals(actual, segment, StringComparison.Ordinal))
                mismatch = true;

            current = Path.Combine(current, actual);
        }

        return File.Exists(current) ? new Result(current, mismatch) : null;
    }

    private static string? FindEntry(string directory, string name, bool isFile)
    {
        var entries = isFile ? Directory.EnumerateFiles(directory) : Directory.EnumerateDirectories(directory);
        string? caseInsensitiveMatch = null;

        foreach (var entry in entries)
        {
            var entryName = Path.GetFileName(entry);
            if (string.Equals(entryName, name, StringComparison.Ordinal))
                return entryName;
            if (caseInsensitiveMatch == null && string.Equals(entryName, name, StringComparison.OrdinalIgnoreCase))
                caseInsensitiveMatch = entryName;
        }

        return caseInsensitiveMatch;
    }
}
