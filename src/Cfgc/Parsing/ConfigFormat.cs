namespace Gefvert.Cfgc.Parsing;

/// <summary>The file format of a configuration file.</summary>
internal enum ConfigFormat
{
    Yaml,
    Json,
}

/// <summary>File naming conventions for definition and compiled files.</summary>
internal static class ConfigFiles
{
    public static readonly string[] DefinitionExtensions = [".def.yaml", ".def.yml", ".def.json"];
    public static readonly string[] CompiledExtensions = [".config.yaml", ".config.yml", ".config.json"];

    public static ConfigFormat FormatOf(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.Equals(".json", StringComparison.OrdinalIgnoreCase) ? ConfigFormat.Json : ConfigFormat.Yaml;
    }

    public static bool IsDefinitionFile(string path) =>
        DefinitionExtensions.Any(x => path.EndsWith(x, StringComparison.OrdinalIgnoreCase));

    public static bool IsCompiledFile(string path) =>
        CompiledExtensions.Any(x => path.EndsWith(x, StringComparison.OrdinalIgnoreCase));

    /// <summary><c>dir/MyApp.def.yaml</c> → <c>dir/MyApp.config.yaml</c>.</summary>
    public static string CompiledPathFor(string definitionPath) =>
        ReplaceSuffix(definitionPath, ".def.", ".config.");

    /// <summary><c>dir/MyApp.def.yaml</c> → <c>dir/MyApp.config.html</c>.</summary>
    public static string HtmlPathFor(string definitionPath)
    {
        var compiled = CompiledPathFor(definitionPath);
        return compiled[..^Path.GetExtension(compiled).Length] + ".html";
    }

    /// <summary><c>MyApp.def.yaml</c> or <c>MyApp.config.json</c> → <c>MyApp</c>.</summary>
    public static string AppNameOf(string path)
    {
        var name = Path.GetFileName(path);
        foreach (var ext in DefinitionExtensions.Concat(CompiledExtensions))
            if (name.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                return name[..^ext.Length];

        return Path.GetFileNameWithoutExtension(name);
    }

    private static string ReplaceSuffix(string path, string from, string to)
    {
        var dir = Path.GetDirectoryName(path);
        var name = Path.GetFileName(path);
        var i = name.LastIndexOf(from, StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            throw new ArgumentException($"'{path}' is not a {from.Trim('.')} file.", nameof(path));

        name = name[..i] + to + name[(i + from.Length)..];
        return string.IsNullOrEmpty(dir) ? name : Path.Combine(dir, name);
    }
}
