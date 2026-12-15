using Gefvert.Cfgc.Diagnostics;
using Gefvert.Cfgc.Model;

namespace Gefvert.Cfgc.Compilation;

/// <summary>
/// Merges configuration trees. Sections merge key by key; values and lists are replaced as a whole.
/// </summary>
internal static class Merger
{
    /// <summary>Merges every environment of <paramref name="source"/> into <paramref name="target"/>.</summary>
    public static void MergeDocument(ConfigDocument target, ConfigDocument source, DiagnosticBag? diagnostics)
    {
        foreach (var (name, section) in source.Environments)
            MergeSection(target.GetOrAddEnvironment(name), section, diagnostics);
    }

    /// <summary>Merges <paramref name="source"/> into <paramref name="target"/>. Source nodes are cloned.</summary>
    public static void MergeSection(ConfigSection target, ConfigSection source, DiagnosticBag? diagnostics)
    {
        foreach (var (key, node) in source.Children)
        {
            if (target.Children.TryGetValue(key, out var existing))
            {
                if (existing is ConfigSection existingSection && node is ConfigSection sourceSection)
                {
                    MergeSection(existingSection, sourceSection, diagnostics);
                    continue;
                }

                if ((existing is ConfigSection) != (node is ConfigSection))
                    diagnostics?.Warning(DiagnosticCodes.MergeKindConflict,
                        $"'{key}' replaces a {existing.KindName} with a {node.KindName}.", node.Location);
            }

            target.Children.Set(key, node.Clone());
        }
    }

    /// <summary>Returns <c>default</c> merged with <paramref name="environment"/>, as a new tree.</summary>
    public static ConfigSection ResolveEnvironment(ConfigDocument document, string environment, DiagnosticBag? diagnostics = null)
    {
        var result = document.Environments.TryGetValue(ConfigDocument.DefaultEnvironment, out var def)
            ? def.CloneSection()
            : new ConfigSection();

        if (!ConfigDocument.IsDefault(environment) && document.Environments.TryGetValue(environment, out var env))
            MergeSection(result, env, diagnostics);

        return result;
    }
}
