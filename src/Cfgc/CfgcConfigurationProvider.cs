using Microsoft.Extensions.Configuration;

namespace Gefvert.Cfgc;

/// <summary>Adds a <see cref="CompiledConfig"/> to an <see cref="IConfigurationBuilder"/>.</summary>
public sealed class CfgcConfigurationSource(CompiledConfig config) : IConfigurationSource
{
    /// <summary>The configuration this source provides.</summary>
    public CompiledConfig Config { get; } = config;

    /// <inheritdoc />
    public IConfigurationProvider Build(IConfigurationBuilder builder)
    {
        // ConfigurationManager (used by WebApplicationBuilder and HostApplicationBuilder) is both the builder and
        // the configuration, so references can be resolved through every configuration source.
        if (builder is IConfiguration root)
            Config.AttachTo(root);

        return new CfgcConfigurationProvider(Config);
    }
}

/// <summary>
/// Provides cfgc values to <see cref="IConfiguration"/>. Values are expanded at every lookup, and the provider
/// reloads (raising change notifications) when the environment changes.
/// </summary>
public sealed class CfgcConfigurationProvider : ConfigurationProvider, IDisposable
{
    private readonly CompiledConfig _config;
    private readonly Dictionary<string, string?> _explicit = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates a provider for a configuration.</summary>
    public CfgcConfigurationProvider(CompiledConfig config)
    {
        _config = config;
        _config.EnvironmentChanged += OnEnvironmentChanged;
    }

    /// <inheritdoc />
    public override void Load()
    {
        // Data lists the keys of the current environment (with raw values, for debugging views). Lookups do
        // not use it: they go through TryGet, which expands macros.
        var data = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in _config.GetAllKeys())
            data[key] = _config.Evaluator.GetRaw(_config.Environment, key);

        lock (_explicit)
            foreach (var (key, value) in _explicit)
                data[key] = value;

        Data = data;
    }

    /// <inheritdoc />
    public override bool TryGet(string key, out string? value)
    {
        lock (_explicit)
        {
            if (_explicit.TryGetValue(key, out var raw))
            {
                value = raw == null ? null : _config.Expand(key, raw);
                return true;
            }
        }

        if (_config.ContainsKey(key))
        {
            value = _config.GetValue(key);
            return true;
        }

        value = null;
        return false;
    }

    /// <inheritdoc />
    public override void Set(string key, string? value)
    {
        lock (_explicit)
            _explicit[key] = value;
        base.Set(key, value);
    }

    /// <inheritdoc />
    public void Dispose() => _config.EnvironmentChanged -= OnEnvironmentChanged;

    /// <inheritdoc />
    public override string ToString() => $"{nameof(CfgcConfigurationProvider)} ({_config.FilePath ?? _config.AppName}, {_config.Environment})";

    private void OnEnvironmentChanged(object? sender, EventArgs e)
    {
        Load();
        OnReload();
    }
}
