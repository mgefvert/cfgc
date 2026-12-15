using System.Collections.Concurrent;
using System.Text;
using Gefvert.Cfgc.Compilation;
using Gefvert.Cfgc.Diagnostics;
using Gefvert.Cfgc.Model;
using Gefvert.Cfgc.Runtime;

namespace Gefvert.Cfgc.Macros;

/// <summary>A reference that could not be resolved during expansion.</summary>
/// <param name="Environment">The environment the reference was evaluated in.</param>
/// <param name="Key">The key whose value contained the reference, if any.</param>
/// <param name="Expression">The macro expression, e.g. <c>db:server</c>.</param>
internal readonly record struct UnresolvedReference(string Environment, string? Key, string Expression);

/// <summary>Options controlling how a <see cref="ConfigEvaluator"/> expands macros.</summary>
internal sealed class EvaluatorOptions
{
    /// <summary>The value of <c>$(@appname)</c>. If null, <c>$(@appname)</c> is left unresolved.</summary>
    public string? AppName { get; init; }

    /// <summary>Leave <c>$(@appname)</c> as a macro (used by lock).</summary>
    public bool PreserveAppName { get; init; }

    /// <summary>
    /// Produce output that will be read as macro text again (used by lock): literal <c>$(</c> is escaped
    /// as <c>$$(</c>, while preserved and unresolved macros are written as macros.
    /// </summary>
    public bool EscapeOutput { get; init; }

    /// <summary>Apply <c>CFGC_</c> environment variable overrides to the current environment.</summary>
    public bool ApplyOverrides { get; init; } = true;

    /// <summary>Reads process environment variables. Replaceable for tests.</summary>
    public Func<string, string?> GetEnvironmentVariable { get; init; } = Environment.GetEnvironmentVariable;

    /// <summary>Called for every reference that cannot be resolved.</summary>
    public Action<UnresolvedReference>? OnUnresolved { get; init; }
}

/// <summary>
/// Holds every environment of a document and expands values on demand. Lookups are case-insensitive.
/// Thread-safe for concurrent reads.
/// </summary>
internal sealed class ConfigEvaluator
{
    private const int MaxDotCandidateDots = 10;

    [ThreadStatic] private static List<(ConfigEvaluator Owner, string Env, string Key)>? t_stack;

    private readonly ConfigDocument _document;
    private readonly EvaluatorOptions _options;
    private readonly string[] _environments;
    private readonly ConcurrentDictionary<string, FlatView> _views = new(StringComparer.OrdinalIgnoreCase);
    private volatile string _current;

    /// <param name="document">A compiled document.</param>
    /// <param name="options">Expansion options.</param>
    /// <param name="environment">The current environment. If null, <c>CFGC_ENV</c> is used, or <c>default</c>.</param>
    public ConfigEvaluator(ConfigDocument document, EvaluatorOptions? options = null, string? environment = null)
    {
        DocumentValidator.ValidateStructure(document);
        _document = document;
        _options = options ?? new EvaluatorOptions();

        _environments = document.LockedEnvironment is { } locked
            ? [locked]
            : [ConfigDocument.DefaultEnvironment, .. document.OrderedEnvironmentNames().Where(x => !ConfigDocument.IsDefault(x))];

        var initial = environment;
        if (string.IsNullOrWhiteSpace(initial))
            initial = _options.GetEnvironmentVariable(EnvironmentNames.EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(initial))
            initial = document.LockedEnvironment ?? ConfigDocument.DefaultEnvironment;

        _current = Normalize(initial);
    }

    public ConfigDocument Document => _document;

    public EvaluatorOptions Options => _options;

    public bool IsLocked => _document.IsLocked;

    /// <summary>All environments, <c>default</c> first. A locked document has only its locked environment.</summary>
    public IReadOnlyList<string> Environments => _environments;

    /// <summary>
    /// Resolves references in the current environment through another configuration source (normally the
    /// whole <c>IConfiguration</c>). It must return fully expanded values, or null if the key does not exist.
    /// </summary>
    public Func<string, string?>? ExternalLookup { get; set; }

    public string CurrentEnvironment
    {
        get => _current;
        set => _current = Normalize(value);
    }

    /// <summary>Returns the canonical name of an environment. Throws if it does not exist.</summary>
    public string Normalize(string environment)
    {
        if (_document.LockedEnvironment is { } locked)
        {
            if (!string.Equals(environment, locked, StringComparison.OrdinalIgnoreCase))
                throw new CfgcException(DiagnosticCodes.LockedEnvironmentMismatch,
                    $"The configuration{SourceSuffix()} is locked to environment '{locked}' and cannot be used as '{environment}'.");
            return locked;
        }

        foreach (var name in _environments)
            if (string.Equals(name, environment, StringComparison.OrdinalIgnoreCase))
                return name;

        throw new CfgcException(DiagnosticCodes.UnknownEnvironment,
            $"Unknown environment '{environment}'{SourceSuffix()}. Available: {string.Join(", ", _environments)}.");
    }

    public bool TryGetEnvironment(string name, out string canonical)
    {
        foreach (var env in _environments)
        {
            if (string.Equals(env, name, StringComparison.OrdinalIgnoreCase))
            {
                canonical = env;
                return true;
            }
        }

        canonical = "";
        return false;
    }

    /// <summary>All keys of an environment (merged with default), in order.</summary>
    public IReadOnlyList<string> GetKeys(string? environment = null) => GetView(environment ?? _current).Keys;

    /// <summary>The raw, unexpanded value of a key, with overrides applied if it is the current environment.</summary>
    public string? GetRaw(string environment, string key, bool applyOverrides = true)
    {
        if (!GetView(environment).Values.TryGetValue(key, out var raw))
            return null;

        if (applyOverrides && _options.ApplyOverrides &&
            string.Equals(environment, _current, StringComparison.OrdinalIgnoreCase))
        {
            var overridden = _options.GetEnvironmentVariable(EnvironmentNames.OverrideVariable(key));
            if (overridden != null)
                return overridden;
        }

        return raw;
    }

    /// <summary>The fully expanded value of a key in the current environment, or null if it does not exist.</summary>
    public string? GetValue(string key) => GetValue(_current, key);

    /// <summary>The fully expanded value of a key in an environment, or null if it does not exist.</summary>
    public string? GetValue(string environment, string key)
    {
        var env = Normalize(environment);
        var raw = GetRaw(env, key);
        return raw == null ? null : ExpandValue(env, key, raw);
    }

    /// <summary>
    /// Expands macros in arbitrary text (used by transform). Nested values always use the default syntax.
    /// </summary>
    public string ExpandText(string text, MacroSyntax syntax, string? environment = null, string? key = null)
    {
        var env = environment == null ? _current : Normalize(environment);
        var sb = new StringBuilder(text.Length);
        ExpandInto(sb, text, new Context(env, key), syntax);
        return sb.ToString();
    }

    /// <summary>Expands a raw value as if it were the value of <paramref name="key"/> in the current environment.</summary>
    public string Expand(string key, string raw) => ExpandValue(_current, key, raw);

    private string ExpandValue(string env, string key, string raw)
    {
        if (!MacroParser.ContainsMacroSyntax(raw, MacroSyntax.Default))
            return raw;

        var stack = t_stack ??= [];
        for (var i = 0; i < stack.Count; i++)
        {
            var entry = stack[i];
            if (ReferenceEquals(entry.Owner, this) &&
                string.Equals(entry.Env, env, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                var chain = stack.Skip(i).Where(x => ReferenceEquals(x.Owner, this)).Select(x => x.Key).Append(key);
                throw new CfgcException(DiagnosticCodes.CircularReference,
                    $"Circular reference in environment '{env}': {string.Join(" -> ", chain)}");
            }
        }

        stack.Add((this, env, key));
        try
        {
            var sb = new StringBuilder(raw.Length);
            ExpandInto(sb, raw, new Context(env, key), MacroSyntax.Default);
            return sb.ToString();
        }
        finally
        {
            stack.RemoveAt(stack.Count - 1);
        }
    }

    private void ExpandInto(StringBuilder sb, string text, Context ctx, MacroSyntax syntax)
    {
        foreach (var segment in MacroParser.Parse(text, syntax))
        {
            if (segment.IsMacro)
                ResolveMacro(sb, segment, ctx);
            else
                AppendLiteral(sb, segment.Text);
        }
    }

    private void AppendLiteral(StringBuilder sb, string text) =>
        sb.Append(_options.EscapeOutput ? MacroSyntax.Default.EscapeLiteral(text) : text);

    private void ResolveMacro(StringBuilder sb, MacroSegment segment, Context ctx)
    {
        var expression = segment.Text.Trim();

        if (expression.StartsWith('@'))
        {
            var name = expression[1..];
            switch (name.ToLowerInvariant())
            {
                case "appname":
                    if (_options.PreserveAppName)
                    {
                        sb.Append(MacroSyntax.Default.Start).Append("@appname").Append(MacroSyntax.Default.End);
                        return;
                    }
                    if (_options.AppName != null)
                    {
                        AppendLiteral(sb, _options.AppName);
                        return;
                    }
                    break;

                case "key" when ctx.Key != null:
                    AppendLiteral(sb, Flattener.LastSegment(ctx.Key));
                    return;

                case "fullkey" when ctx.Key != null:
                    AppendLiteral(sb, ctx.Key);
                    return;

                case "env":
                    AppendLiteral(sb, ctx.Env);
                    return;

                default:
                    // $(@uat:db:server) is accepted as an alias for $(uat:db:server).
                    if (name.Contains(Flattener.Separator) && TryResolveReference(name, ctx, out var qualified))
                    {
                        sb.Append(qualified);
                        return;
                    }
                    break;
            }
        }
        else if (TryResolveReference(expression, ctx, out var value))
        {
            sb.Append(value);
            return;
        }

        _options.OnUnresolved?.Invoke(new UnresolvedReference(ctx.Env, ctx.Key, expression));
        sb.Append(segment.Original);
    }

    /// <summary>Resolves a reference to its expanded value (already in output form).</summary>
    private bool TryResolveReference(string expression, Context ctx, out string value)
    {
        Target? found = null;
        string? foundCandidate = null;

        foreach (var candidate in Candidates(expression))
        {
            if (!TryLocate(candidate, ctx, out var target))
                continue;

            if (found != null)
                throw new CfgcException(DiagnosticCodes.AmbiguousReference,
                    $"$({expression}) is ambiguous: both '{foundCandidate}' and '{candidate}' exist. Use ':' as the separator.");

            found = target;
            foundCandidate = candidate;
        }

        if (found is not { } t)
        {
            value = "";
            return false;
        }

        value = t.External ?? ExpandValue(t.Env, t.Key, GetRaw(t.Env, t.Key, applyOverrides: !t.Qualified)!);
        return true;
    }

    private bool TryLocate(string candidate, Context ctx, out Target target)
    {
        var env = ctx.Env;
        var key = candidate;
        var qualified = false;

        var colon = candidate.IndexOf(Flattener.Separator);
        if (colon > 0 && TryGetEnvironment(candidate[..colon], out var qualifiedEnv))
        {
            env = qualifiedEnv;
            key = candidate[(colon + 1)..];
            qualified = true;
        }

        if (!qualified && ExternalLookup is { } external &&
            string.Equals(env, _current, StringComparison.OrdinalIgnoreCase))
        {
            var value = external(key);
            target = new Target(env, key, qualified, value);
            return value != null;
        }

        target = new Target(env, key, qualified, null);
        return GetView(env).Values.ContainsKey(key);
    }

    /// <summary>
    /// <c>a:b.c</c> is taken literally. <c>a.b.c</c> may mean <c>a:b:c</c>, <c>a:b.c</c>, <c>a.b:c</c> or <c>a.b.c</c>.
    /// </summary>
    private static IEnumerable<string> Candidates(string expression)
    {
        if (expression.Contains(Flattener.Separator) || !expression.Contains('.'))
            return [expression];

        var parts = expression.Split('.');
        var dots = parts.Length - 1;
        if (dots > MaxDotCandidateDots)
            return [string.Join(Flattener.Separator, parts), expression];

        var result = new List<string>(1 << dots);
        for (var mask = (1 << dots) - 1; mask >= 0; mask--)
        {
            var sb = new StringBuilder(parts[0]);
            for (var i = 1; i < parts.Length; i++)
                sb.Append((mask & (1 << (i - 1))) != 0 ? Flattener.Separator : '.').Append(parts[i]);
            result.Add(sb.ToString());
        }

        return result;
    }

    private FlatView GetView(string environment)
    {
        // A locked document keeps its values in 'default'.
        var name = _document.IsLocked ? ConfigDocument.DefaultEnvironment : environment;
        return _views.GetOrAdd(name, n => new FlatView(Flattener.Flatten(Merger.ResolveEnvironment(_document, n))));
    }

    private string SourceSuffix() => _document.SourcePath is { } path ? $" in {Path.GetFileName(path)}" : "";

    private readonly record struct Context(string Env, string? Key);

    private readonly record struct Target(string Env, string Key, bool Qualified, string? External);

    private sealed class FlatView
    {
        public FlatView(List<FlatEntry> entries)
        {
            Keys = entries.Select(x => x.Key).ToArray();
            Values = new Dictionary<string, string>(entries.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
                Values[entry.Key] = entry.Value.Value;
        }

        public IReadOnlyList<string> Keys { get; }

        public Dictionary<string, string> Values { get; }
    }
}
