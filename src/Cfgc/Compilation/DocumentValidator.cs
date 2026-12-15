using Gefvert.Cfgc.Diagnostics;
using Gefvert.Cfgc.Model;
using Gefvert.Cfgc.Runtime;

namespace Gefvert.Cfgc.Compilation;

/// <summary>Structural checks on a compiled document.</summary>
internal static class DocumentValidator
{
    /// <summary>Checks that apply to every document, compiled or loaded. Throws on errors.</summary>
    public static void ValidateStructure(ConfigDocument document)
    {
        foreach (var (envName, section) in document.Environments)
        foreach (var (key, node) in section.Children)
        {
            if (document.Environments.ContainsKey(key))
                throw new CfgcException(DiagnosticCodes.SectionNamedLikeEnvironment,
                    $"'{key}' in environment '{envName}' has the same name as an environment. " +
                    $"This would make references like $({key}:...) ambiguous; rename the section.", node.Location);
        }
    }

    /// <summary>Full validation done at compile time. Reports warnings; throws on errors.</summary>
    public static void Validate(ConfigDocument document, DiagnosticBag diagnostics)
    {
        ValidateStructure(document);

        // Report sections overridden by values (or vice versa) between default and each environment.
        foreach (var name in document.Environments.Keys.Where(x => !ConfigDocument.IsDefault(x)))
            Merger.ResolveEnvironment(document, name, diagnostics);

        CheckOverrideNames(document, diagnostics);
    }

    private static void CheckOverrideNames(ConfigDocument document, DiagnosticBag diagnostics)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var reported = new HashSet<string>(StringComparer.Ordinal);

        foreach (var envName in document.Environments.Keys)
        foreach (var entry in Flattener.Flatten(Merger.ResolveEnvironment(document, envName)))
        {
            var variable = EnvironmentNames.OverrideVariable(entry.Key);

            if (EnvironmentNames.IsReserved(variable) && reported.Add(variable))
            {
                diagnostics.Warning(DiagnosticCodes.OverrideNameCollision,
                    $"The override variable for '{entry.Key}' would be {variable}, which is reserved by cfgc. It cannot be overridden.",
                    entry.Value.Location);
                continue;
            }

            if (names.TryGetValue(variable, out var other))
            {
                if (!string.Equals(other, entry.Key, StringComparison.OrdinalIgnoreCase) && reported.Add(variable))
                    diagnostics.Warning(DiagnosticCodes.OverrideNameCollision,
                        $"'{other}' and '{entry.Key}' both map to the override variable {variable}. Avoid '_' in key names.",
                        entry.Value.Location);
            }
            else
            {
                names[variable] = entry.Key;
            }
        }
    }
}
