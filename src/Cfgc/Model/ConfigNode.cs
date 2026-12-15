using Gefvert.Cfgc.Diagnostics;

namespace Gefvert.Cfgc.Model;

/// <summary>A node in a configuration tree: a value, a section or a list.</summary>
internal abstract class ConfigNode
{
    public SourceLocation? Location { get; init; }

    public abstract ConfigNode Clone();

    public abstract string KindName { get; }
}

/// <summary>A scalar value. All values are strings.</summary>
internal sealed class ConfigValue(string value, bool quoted) : ConfigNode
{
    public string Value { get; } = value;

    /// <summary>
    /// True if the value was a quoted string in the source. Writers use this to decide whether
    /// a value like <c>true</c> or <c>123</c> must be quoted in the output.
    /// </summary>
    public bool Quoted { get; } = quoted;

    public override ConfigNode Clone() => new ConfigValue(Value, Quoted) { Location = Location };

    public override string KindName => "value";

    public override string ToString() => Value;
}

/// <summary>An ordered, case-insensitive set of named child nodes.</summary>
internal sealed class ConfigSection : ConfigNode
{
    public OrderedMap<ConfigNode> Children { get; } = new();

    public override ConfigNode Clone() => CloneSection();

    public ConfigSection CloneSection()
    {
        var result = new ConfigSection { Location = Location };
        foreach (var (key, node) in Children)
            result.Children.TryAdd(key, node.Clone());
        return result;
    }

    public override string KindName => "section";
}

/// <summary>A list of nodes. Lists are always replaced as a whole when merged.</summary>
internal sealed class ConfigList : ConfigNode
{
    public List<ConfigNode> Items { get; } = [];

    public override ConfigNode Clone()
    {
        var result = new ConfigList { Location = Location };
        result.Items.AddRange(Items.Select(x => x.Clone()));
        return result;
    }

    public override string KindName => "list";
}
