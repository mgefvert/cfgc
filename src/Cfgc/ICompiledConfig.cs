using System.Diagnostics.CodeAnalysis;

namespace Gefvert.Cfgc;

/// <summary>
/// Access to a compiled cfgc configuration: the current environment, and expanded values.
/// Registered in dependency injection by <c>AddCfgc</c>.
/// </summary>
public interface ICompiledConfig
{
    /// <summary>The application name, as used by <c>$(@appname)</c>.</summary>
    string AppName { get; }

    /// <summary>The configuration file that was loaded, if any.</summary>
    string? FilePath { get; }

    /// <summary>
    /// The current environment. Setting it switches every lookup to the new environment and raises the
    /// configuration change notification (so <c>IOptionsMonitor</c> sees new values).
    /// </summary>
    /// <exception cref="CfgcException">The environment does not exist, or the configuration is locked.</exception>
    string Environment { get; set; }

    /// <summary>True if the configuration file was locked to a single environment by <c>cfgc lock</c>.</summary>
    bool IsLocked { get; }

    /// <summary>All environments, <c>default</c> first. A locked configuration has only its locked environment.</summary>
    string[] GetAllEnvironments();

    /// <summary>All keys in the current environment, e.g. <c>ConnectionStrings:Main</c>.</summary>
    string[] GetAllKeys();

    /// <summary>The fully expanded value of a key in the current environment, or null if it does not exist.</summary>
    string? this[string key] { get; }

    /// <summary>The fully expanded value of a key in the current environment, or null if it does not exist.</summary>
    string? GetValue(string key);

    /// <summary>
    /// Binds the whole configuration to a new <typeparamref name="T"/>. When attached to an <c>IConfiguration</c>,
    /// this binds the whole configuration stack.
    /// </summary>
    [RequiresUnreferencedCode("Binding uses reflection. Use the configuration binder source generator for trimmed applications.")]
    [RequiresDynamicCode("Binding may require dynamic code.")]
    T GetRootOptions<T>();

    /// <summary>Binds a section to a new <typeparamref name="T"/>. If <paramref name="name"/> is null, the type name is used.</summary>
    [RequiresUnreferencedCode("Binding uses reflection. Use the configuration binder source generator for trimmed applications.")]
    [RequiresDynamicCode("Binding may require dynamic code.")]
    T GetSectionOptions<T>(string? name = null);
}
