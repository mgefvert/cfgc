using System.Diagnostics.CodeAnalysis;
using Gefvert.Cfgc.Diagnostics;
using Gefvert.Cfgc.Macros;
using Gefvert.Cfgc.Model;
using Gefvert.Cfgc.Parsing;
using Gefvert.Cfgc.Runtime;
using Microsoft.Extensions.Configuration;

namespace Gefvert.Cfgc;

/// <summary>Options for loading a <see cref="CompiledConfig"/>.</summary>
public sealed class CompiledConfigOptions
{
    /// <summary>
    /// The configuration file, or a directory to look for <c>{AppName}.config.yaml</c> / <c>.yml</c> / <c>.json</c> in.
    /// Defaults to the application directory (<see cref="AppContext.BaseDirectory"/>).
    /// </summary>
    public string? Path { get; set; }

    /// <summary>The initial environment. Defaults to the <c>CFGC_ENV</c> environment variable, or <c>default</c>.</summary>
    public string? Environment { get; set; }

    /// <summary>Reads process environment variables (<c>CFGC_ENV</c> and <c>CFGC_</c> overrides). For testing.</summary>
    public Func<string, string?>? GetEnvironmentVariable { get; set; }
}

/// <summary>
/// A compiled cfgc configuration with all environments in memory. Values are expanded lazily, at every lookup.
/// Use it directly, or through <c>IConfiguration</c> with <c>AddCfgc</c>.
/// </summary>
public sealed class CompiledConfig : ICompiledConfig
{
    private static CompiledConfig? _sCurrent;

    private readonly ConfigEvaluator _evaluator;
    private IConfiguration? _root;

    private CompiledConfig(string appName, string? filePath, ConfigDocument document, CompiledConfigOptions options)
    {
        AppName = appName;
        FilePath = filePath;
        _evaluator = new ConfigEvaluator(document, new EvaluatorOptions
        {
            AppName = appName,
            ApplyOverrides = true,
            GetEnvironmentVariable = options.GetEnvironmentVariable ?? System.Environment.GetEnvironmentVariable,
        }, options.Environment);
    }

    /// <summary>The configuration created by <see cref="Bootstrap(string, string[])"/>, if it has been called.</summary>
    public static CompiledConfig? Current => _sCurrent;

    /// <inheritdoc />
    public string AppName { get; }

    /// <inheritdoc />
    public string? FilePath { get; }

    /// <inheritdoc />
    public bool IsLocked => _evaluator.IsLocked;

    /// <inheritdoc />
    public string Environment
    {
        get => _evaluator.CurrentEnvironment;
        set
        {
            var previous = _evaluator.CurrentEnvironment;
            _evaluator.CurrentEnvironment = value;
            if (!string.Equals(previous, _evaluator.CurrentEnvironment, StringComparison.Ordinal))
                EnvironmentChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised when <see cref="Environment"/> changes.</summary>
    public event EventHandler? EnvironmentChanged;

    /// <inheritdoc />
    public string? this[string key] => GetValue(key);

    internal ConfigEvaluator Evaluator => _evaluator;

    /// <summary>Loads <c>{appName}.config.yaml</c> (or <c>.yml</c> / <c>.json</c>) from the application directory.</summary>
    /// <exception cref="CfgcException">The file is missing or invalid, or the environment does not exist.</exception>
    public static CompiledConfig Load(string appName, CompiledConfigOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appName);
        options ??= new CompiledConfigOptions();

        var path = FindFile(appName, options.Path ?? AppContext.BaseDirectory);
        var document = DocumentReader.ReadFile(path, DocumentKind.Compiled);
        return new CompiledConfig(appName, path, document, options);
    }

    /// <summary>Loads <c>{appName}.config.yaml</c> from a specific file or directory.</summary>
    public static CompiledConfig Load(string appName, string path) =>
        Load(appName, new CompiledConfigOptions { Path = path });

    /// <summary>Creates a configuration from YAML or JSON text in the compiled format.</summary>
    public static CompiledConfig Parse(string appName, string text, bool json = false, CompiledConfigOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appName);
        var document = DocumentReader.Parse(text, $"{appName}.config.{(json ? "json" : "yaml")}",
            json ? ConfigFormat.Json : ConfigFormat.Yaml, DocumentKind.Compiled);
        return new CompiledConfig(appName, null, document, options ?? new CompiledConfigOptions());
    }

    /// <summary>
    /// Loads the configuration at program startup, before the host is created, and exports the given sections
    /// as process environment variables. Use this for settings that the host reads before configuration is
    /// available, such as <c>ASPNETCORE_ENVIRONMENT</c>:
    /// <code>
    /// CompiledConfig.Bootstrap("MyApp", "AspNetCore", "DotNet");
    /// var builder = WebApplication.CreateBuilder(args);
    /// builder.AddCfgc("MyApp");
    /// </code>
    /// <c>AspNetCore:Environment</c> is exported as <c>ASPNETCORE_ENVIRONMENT</c>, overwriting any existing value.
    /// The loaded configuration becomes <see cref="Current"/>, and is reused by <c>AddCfgc</c>.
    /// </summary>
    /// <param name="appName">The application name.</param>
    /// <param name="exportSections">Sections to export, e.g. <c>AspNetCore</c> and <c>DotNet</c>.</param>
    public static CompiledConfig Bootstrap(string appName, string[] exportSections) =>
        Bootstrap(appName, new CompiledConfigOptions(), exportSections);

    /// <inheritdoc cref="Bootstrap(string, string[])"/>
    public static CompiledConfig Bootstrap(string appName, CompiledConfigOptions options, params string[] exportSections)
    {
        var config = Load(appName, options);
        foreach (var (name, value) in config.GetExports(exportSections))
            System.Environment.SetEnvironmentVariable(name, value);

        _sCurrent = config;
        return config;
    }

    /// <summary>
    /// The environment variables that <see cref="Bootstrap(string, string[])"/> exports for the given sections:
    /// <c>AspNetCore:Environment</c> → <c>ASPNETCORE_ENVIRONMENT</c>.
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, string>> GetExports(params string[] sections)
    {
        var prefixes = sections.Select(x => x.Trim().TrimEnd(':')).Where(x => x.Length > 0).ToArray();
        return _evaluator.GetKeys()
            .Where(key => prefixes.Any(p => key.Equals(p, StringComparison.OrdinalIgnoreCase) ||
                                            key.StartsWith(p + ":", StringComparison.OrdinalIgnoreCase)))
            .Select(key => new KeyValuePair<string, string>(EnvironmentNames.ExportVariable(key), GetValue(key) ?? ""))
            .ToList();
    }

    /// <inheritdoc />
    public string[] GetAllEnvironments() => _evaluator.Environments.ToArray();

    /// <inheritdoc />
    public string[] GetAllKeys() => _evaluator.GetKeys().ToArray();

    /// <inheritdoc />
    public string? GetValue(string key) => _evaluator.GetValue(key);

    /// <summary>The fully expanded value of a key in a specific environment.</summary>
    public string? GetValue(string environment, string key) => _evaluator.GetValue(environment, key);

    /// <inheritdoc />
    [RequiresUnreferencedCode("Binding uses reflection. Use the configuration binder source generator for trimmed applications.")]
    [RequiresDynamicCode("Binding may require dynamic code.")]
    public T GetRootOptions<T>() => Bind<T>(AsConfiguration());

    /// <inheritdoc />
    [RequiresUnreferencedCode("Binding uses reflection. Use the configuration binder source generator for trimmed applications.")]
    [RequiresDynamicCode("Binding may require dynamic code.")]
    public T GetSectionOptions<T>(string? name = null) => Bind<T>(AsConfiguration().GetSection(name ?? typeof(T).Name));

    /// <summary>
    /// Resolves <c>$(...)</c> references in the current environment through <paramref name="root"/>, so values can
    /// come from any configuration source. Done automatically by <c>AddCfgc</c> on hosts.
    /// </summary>
    public void AttachTo(IConfiguration root)
    {
        _root = root;
        _evaluator.ExternalLookup = key => root[key];
    }

    internal bool ContainsKey(string key) => _evaluator.GetRaw(_evaluator.CurrentEnvironment, key, applyOverrides: false) != null;

    internal string Expand(string key, string raw) => _evaluator.Expand(key, raw);

    private IConfiguration AsConfiguration() =>
        _root ?? new ConfigurationBuilder().Add(new CfgcConfigurationSource(this)).Build();

    [RequiresUnreferencedCode("Binding uses reflection.")]
    [RequiresDynamicCode("Binding may require dynamic code.")]
    private static T Bind<T>(IConfiguration configuration)
    {
        var result = configuration.Get<T>();
        if (result != null)
            return result;

        // No values: return an empty instance rather than null, when the type allows it.
        return typeof(T).IsValueType || typeof(T).GetConstructor(Type.EmptyTypes) != null
            ? (T)Activator.CreateInstance(typeof(T))!
            : default!;
    }

    private static string FindFile(string appName, string path)
    {
        if (File.Exists(path))
            return Path.GetFullPath(path);

        if (!Directory.Exists(path))
            throw new CfgcException(DiagnosticCodes.FileNotFound, $"Configuration file or directory not found: {path}");

        var candidates = ConfigFiles.CompiledExtensions
            .Select(ext => Path.Combine(path, appName + ext))
            .Where(File.Exists)
            .ToList();

        return candidates.Count switch
        {
            1 => Path.GetFullPath(candidates[0]),
            0 => throw new CfgcException(DiagnosticCodes.FileNotFound,
                $"No configuration file for '{appName}' found in {path} (expected {appName}.config.yaml or {appName}.config.json)."),
            _ => throw new CfgcException(DiagnosticCodes.FileNotFound,
                $"More than one configuration file for '{appName}' found in {path}: " +
                $"{string.Join(", ", candidates.Select(Path.GetFileName))}. Delete the one that is not used."),
        };
    }
}
